using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia.Media.Fonts.Tables;
using Avalonia.Media.TextFormatting.Unicode;
using Avalonia.Platform;

namespace Avalonia.Media.Fonts
{
    public abstract class FontCollectionBase : IFontCollection
    {
        private static readonly Comparer<FontFamily> FontFamilyNameComparer =
            Comparer<FontFamily>.Create((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        // Make this internal for testing purposes
        internal readonly ConcurrentDictionary<string, ConcurrentDictionary<FontCollectionKey, GlyphTypeface?>> _glyphTypefaceCache =
            new(StringComparer.OrdinalIgnoreCase);

        // Cache of resolved script/culture fallback family names. A non-null value is the preferred
        // fallback family for that script bucket: a Tier B hint that is still re-checked for coverage
        // per codepoint, and which does NOT by itself suppress a platform call. A null value is a
        // *negative* entry that prevents repeated platform-fallback calls for the same script bucket.
        private readonly ConcurrentDictionary<ScriptFallbackKey, string?> _scriptFallbackCache = new();

        private readonly object _fontFamiliesLock = new();
        private volatile FontFamily[] _fontFamilies = Array.Empty<FontFamily>();
        private readonly IFontManagerImpl _fontManagerImpl;
        private readonly IAssetLoader _assetLoader;

        private readonly record struct ScriptFallbackKey(Script Script, string? CultureName);

        protected FontCollectionBase()
        {
            _fontManagerImpl = AvaloniaLocator.Current.GetRequiredService<IFontManagerImpl>();
            _assetLoader = AvaloniaLocator.Current.GetRequiredService<IAssetLoader>();
        }

        public abstract Uri Key { get; }

        public int Count => _fontFamilies.Length;

        public FontFamily this[int index] => _fontFamilies[index];

        public virtual bool TryMatchCharacter(int codepoint, FontStyle style, FontWeight weight, FontStretch stretch,
            string? familyName, CultureInfo? culture, out Typeface match)
            => TryMatchCharacter(codepoint, style, weight, stretch, familyName, culture, Script.Unknown, out match);

        /// <summary>
        /// Character-to-typeface match with an optional shaping-capability constraint. When
        /// <paramref name="shapingScript"/> is a complex script, only candidates that can shape it
        /// (<see cref="GlyphTypeface.CanShapeScript"/>) are considered; <see cref="Script.Unknown"/>
        /// imposes no constraint and is identical to the public overload.
        /// </summary>
        internal bool TryMatchCharacter(int codepoint, FontStyle style, FontWeight weight, FontStretch stretch,
            string? familyName, CultureInfo? culture, Script shapingScript, out Typeface match)
        {
            match = default;

            var key = new FontCollectionKey { Style = style, Weight = weight, Stretch = stretch };
            var cp = new Codepoint((uint)codepoint);
            var script = cp.Script;
            var refinedScript = FontFallbackScriptHints.RefineWithCulture(cp, culture);
            var scriptKey = new ScriptFallbackKey(refinedScript, culture?.Name);

            // --- Tier A: requested family, coverage-checked, culture-compatible ---
            if (familyName != null &&
                _glyphTypefaceCache.TryGetValue(familyName, out var requestedFamily) &&
                TryGetCoveringMatchForFamily(familyName, requestedFamily, key, codepoint, culture, shapingScript, allowSymbolAlias: true, out var requestedGlyphTypeface) &&
                IsCultureCompatible(requestedGlyphTypeface, culture, script))
            {
                match = BuildTypefaceWithSynthesis(requestedGlyphTypeface, key);
                return true;
            }

            // --- Tier B: cached script/culture resolution ---
            if (FontFallbackScriptHints.IsLocaleSensitive(refinedScript) || culture != null)
            {
                if (_scriptFallbackCache.TryGetValue(scriptKey, out var cachedFamily) &&
                    cachedFamily != null &&
                    !string.Equals(cachedFamily, familyName, StringComparison.OrdinalIgnoreCase) &&
                    _glyphTypefaceCache.TryGetValue(cachedFamily, out var cachedTypefaces) &&
                    TryGetCoveringMatchForFamily(cachedFamily, cachedTypefaces, key, codepoint, culture, shapingScript, allowSymbolAlias: false, out var cachedGlyphTypeface))
                {
                    match = BuildTypefaceWithSynthesis(cachedGlyphTypeface, key);
                    return true;
                }
            }

            // --- Tier C: deterministic cache sweep (non last-resort), culture-scored ---
            if (TryMatchInCache(codepoint, key, familyName, culture, script, refinedScript, shapingScript, isLastResort: false, out var bestGt, out var bestFamilyName))
            {
                // The sweep returns the nearest cached key for the winning family. A codepoint the
                // bucket family can't cover (e.g. the Simplified-only 华 when the bucket is a JP font)
                // lands here, so the platform's match for the requested key is needed here too:
                // otherwise a Bold face cached for an earlier run is rendered for a Normal request.
                if (_glyphTypefaceCache.TryGetValue(bestFamilyName, out var bestFamily))
                {
                    bestGt = PreferPlatformMatch(bestGt, bestFamilyName, bestFamily, key, codepoint, culture,
                        shapingScript, allowSymbolAlias: false);
                }

                if (FontFallbackScriptHints.IsLocaleSensitive(refinedScript) || culture != null)
                {
                    _scriptFallbackCache.TryAdd(scriptKey, bestFamilyName);
                }

                match = BuildTypefaceWithSynthesis(bestGt, key);
                return true;
            }

            // --- Tier D: platform fallback ---
            // Only a *negative* cache entry (the platform had no font for this script bucket)
            // suppresses a retry. A *positive* entry must not: it records a preferred family for the
            // bucket, but that family may not cover THIS codepoint - e.g. 中 (U+4E2D) resolves to a CJK
            // font that lacks the Simplified-only 华 (U+534E) - and the platform resolves per codepoint,
            // so it may still place a codepoint the bucket's font cannot. Reaching Tier D already means
            // no cached family covered this codepoint.
            // Skipped for shaping-constrained queries: the platform match is not capability-checked,
            // and the caller's unconstrained pass already covers the platform path (so the negative
            // cache stays consistent with unconstrained lookups).
            if (shapingScript == Script.Unknown)
            {
                var hasCacheEntry = _scriptFallbackCache.TryGetValue(scriptKey, out var cachedFamily);
                var platformAlreadyAttempted = hasCacheEntry && cachedFamily is null;

                // A symbol font the text did not ask for is no match, but says nothing about the rest of the
                // bucket either, so it must not leave a negative entry behind.
                var rejectedSymbolFont = false;

                if (!platformAlreadyAttempted &&
                    TryMatchCharacterFromPlatform(codepoint, key, familyName, culture, out var platformGt) &&
                    !(rejectedSymbolFont = platformGt.CharacterToGlyphMap.IsSymbolAlias(codepoint) &&
                        (familyName == null || !IsOfFamily(platformGt, familyName))))
                {
                    // Keep any existing positive hint (TryAdd won't overwrite); registering the match
                    // lets later lookups for this codepoint be served by Tier C without the platform.
                    _scriptFallbackCache.TryAdd(scriptKey, GetResolvableFamilyName(platformGt));

                    // A face of the requested family is also its answer for the requested key, where
                    // Tier A looks for it, so a later request does not ask the platform again.
                    if (familyName != null && IsOfFamily(platformGt, familyName))
                    {
                        TryAddGlyphTypeface(familyName, key, platformGt);
                    }

                    match = BuildTypefaceWithSynthesis(platformGt, key);
                    return true;
                }

                // Record a negative only when nothing was cached for the bucket yet, so a positive hint
                // for one codepoint isn't downgraded to a negative by another the platform can't place.
                if (!hasCacheEntry && !rejectedSymbolFont)
                {
                    _scriptFallbackCache.TryAdd(scriptKey, null);
                }
            }

            // --- Tier E: last-resort cache sweep ---
            if (TryMatchInCache(codepoint, key, familyName, culture, script, refinedScript, shapingScript, isLastResort: true, out var lrGt, out _))
            {
                match = BuildTypefaceWithSynthesis(lrGt, key);
                return true;
            }

            return false;
        }

        private bool TryMatchInCache(
            int codepoint,
            FontCollectionKey key,
            string? skipFamilyName,
            CultureInfo? culture,
            Script script,
            Script refinedScript,
            Script shapingScript,
            bool isLastResort,
            [NotNullWhen(true)] out GlyphTypeface? bestGlyphTypeface,
            [NotNullWhen(true)] out string? bestFamilyName)
        {
            bestGlyphTypeface = null;
            bestFamilyName = null;

            // Iterate the sorted family snapshot for deterministic order.
            var snapshot = _fontFamilies;
            var bestScore = int.MinValue;

            for (var i = 0; i < snapshot.Length; i++)
            {
                var familyName = snapshot[i].Name;

                if (skipFamilyName != null && string.Equals(familyName, skipFamilyName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!_glyphTypefaceCache.TryGetValue(familyName, out var glyphTypefaces))
                {
                    continue;
                }

                if (!TryGetCoveringMatch(glyphTypefaces, key, codepoint, isLastResort, shapingScript, allowSymbolAlias: false, out var candidate))
                {
                    continue;
                }

                var score = ScoreCandidate(candidate, key, culture, script, refinedScript);

                if (score > bestScore)
                {
                    bestScore = score;
                    bestGlyphTypeface = candidate;
                    bestFamilyName = familyName;
                }
            }

            return bestGlyphTypeface != null;
        }

        private static int ScoreCandidate(
            GlyphTypeface candidate,
            FontCollectionKey requestedKey,
            CultureInfo? culture,
            Script script,
            Script refinedScript)
        {
            var score = 0;

            // Exact culture match in the font's name table.
            if (culture != null && candidate.FamilyNames.ContainsKey(culture))
            {
                score += 8;
            }
            else if (culture != null)
            {
                var parent = culture.Parent;

                if (parent != null && parent != CultureInfo.InvariantCulture && candidate.FamilyNames.ContainsKey(parent))
                {
                    score += 4;
                }
            }

            // Self-declared culture coverage via OS/2 codepage bits or meta dlng/slng.
            if (culture != null && FontFallbackScriptHints.IsFontCompatibleWithCulture(candidate, culture))
            {
                score += 4;
            }

            // Font's primary script aligns with the requested script — ask the font directly.
            if (FontFallbackScriptHints.IsLocaleSensitive(refinedScript))
            {
                if (candidate.SupportsScript(refinedScript))
                {
                    score += 2;
                }
                else if (refinedScript != script && candidate.SupportsScript(script))
                {
                    score += 1;
                }
            }

            if (candidate.ToFontCollectionKey() == requestedKey)
            {
                score += 1;
            }

            return score;
        }

        private static bool IsCultureCompatible(GlyphTypeface candidate, CultureInfo? culture, Script script)
        {
            // If no culture or codepoint is locale-insensitive, the candidate is fine.
            if (culture == null || !FontFallbackScriptHints.IsLocaleSensitive(script))
            {
                return true;
            }

            // Positive signal from the font's own self-declaration (OS/2 codepage bits or meta dlng/slng).
            // When the font declares coverage we accept it as compatible regardless of localized names.
            if (FontFallbackScriptHints.IsFontCompatibleWithCulture(candidate, culture))
            {
                return true;
            }

            // If the font has no localized family names at all, treat as compatible (no negative signal).
            if (candidate.FamilyNames.Count == 0)
            {
                return true;
            }

            if (candidate.FamilyNames.ContainsKey(culture))
            {
                return true;
            }

            var parent = culture.Parent;

            if (parent != null && parent != CultureInfo.InvariantCulture && candidate.FamilyNames.ContainsKey(parent))
            {
                return true;
            }

            // The font advertises localized names but not for this culture — reject so Tier C can score.
            return false;
        }

        private Typeface BuildTypefaceWithSynthesis(GlyphTypeface glyphTypeface, FontCollectionKey requestedKey)
        {
            var familyName = GetResolvableFamilyName(glyphTypeface);

            // The fallback search already found a font face that maps the codepoint. Synthesis
            // (re-loading the stream with FontSimulations) is unsafe here: with .ttc collections
            // the platform may resolve a different face from the same stream (e.g. asking for an
            // oblique simulation of "Yu Gothic UI" returns "Yu Gothic Medium"). Accept the matched
            // glyph typeface as-is and pre-cache it under the requested key so later
            // GlyphTypeface lookups via the returned Typeface short-circuit through the cache. A face
            // that reports the requested key can still be cached under another one only, since the
            // platform can list a font file at a weight the file does not declare.
            TryAddGlyphTypeface(familyName, requestedKey, glyphTypeface);

            return new Typeface(
                CreateFontFamily(familyName),
                requestedKey.Style,
                requestedKey.Weight,
                requestedKey.Stretch);
        }

        /// <summary>
        /// Gets the family name under which this collection resolves a face that a character match
        /// found. It is the name the face reports, unless the collection cannot look that name up.
        /// </summary>
        private protected virtual string GetResolvableFamilyName(GlyphTypeface glyphTypeface) => glyphTypeface.FamilyName;

        private FontFamily CreateFontFamily(string familyName)
        {
            // A font family string holds one '#', between the collection key and the name. A name with
            // its own, such as "8a##fallback" on Android, is only parsed as a name without the key, and
            // a name without a key resolves in the system font collection.
            return new FontFamily(familyName.Contains('#') ? familyName : Key.AbsoluteUri + "#" + familyName);
        }

        /// <summary>
        /// Hook for platform-backed collections (e.g. <see cref="SystemFontCollection"/>) to consult
        /// the underlying font manager for a fallback typeface. Invoked at most once per
        /// (script-bucket, culture) pair from <see cref="FontCollectionBase.TryMatchCharacter(int, FontStyle, FontWeight, FontStretch, string?, CultureInfo?, out Typeface)"/>.
        /// </summary>
        protected virtual bool TryMatchCharacterFromPlatform(
            int codepoint,
            FontCollectionKey key,
            string? familyName,
            CultureInfo? culture,
            [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            glyphTypeface = null;
            return false;
        }

        /// <summary>
        /// Resolves a covering face for a single family at the requested key. Takes the cheap cached
        /// covering match first (an exact-key hit needs nothing more) and only asks the platform when
        /// that match differs in any axis, so a Bold (or Italic, or Condensed) face cached for one run
        /// is not reused for a differently-keyed request of the same family.
        /// </summary>
        private bool TryGetCoveringMatchForFamily(
            string familyName,
            ConcurrentDictionary<FontCollectionKey, GlyphTypeface?> glyphTypefaces,
            FontCollectionKey key,
            int codepoint,
            CultureInfo? culture,
            Script shapingScript,
            bool allowSymbolAlias,
            [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            if (!TryGetCoveringMatch(glyphTypefaces, key, codepoint, isLastResort: false, shapingScript, allowSymbolAlias, out glyphTypeface))
            {
                return false;
            }

            glyphTypeface = PreferPlatformMatch(glyphTypeface, familyName, glyphTypefaces, key, codepoint, culture,
                shapingScript, allowSymbolAlias);
            return true;
        }

        /// <summary>
        /// When <paramref name="glyphTypeface"/>, a covering face cached for <paramref name="familyName"/>,
        /// differs from the requested <paramref name="key"/> in any axis (style, weight or stretch) and is
        /// not the face already chosen for that key, asks the platform for the family's face at the
        /// requested key via <see cref="TryMatchCharacterFromPlatform"/> and returns it when it covers
        /// the codepoint and can shape; otherwise returns the input unchanged. A collection without a
        /// platform keeps the neighbouring match.
        /// </summary>
        /// <remarks>
        /// The cache holds only the faces earlier requests resolved, so its nearest face can be one the
        /// platform judged worse, such as an italic face for an upright request. The platform matches
        /// the request against every face of the family, so its answer is the match even when it is
        /// not the requested key, as for a SemiBold request a family answers with its Bold face. An
        /// answer of that family is cached under the requested key of <paramref name="familyName"/>,
        /// where the next request for it looks.
        /// </remarks>
        private GlyphTypeface PreferPlatformMatch(
            GlyphTypeface glyphTypeface,
            string familyName,
            ConcurrentDictionary<FontCollectionKey, GlyphTypeface?> glyphTypefaces,
            FontCollectionKey key,
            int codepoint,
            CultureInfo? culture,
            Script shapingScript,
            bool allowSymbolAlias)
        {
            // A face cached under the requested key is the answer chosen for that key, so the platform
            // would only return it again.
            if (glyphTypefaces.TryGetValue(key, out var cached) && ReferenceEquals(cached, glyphTypeface))
            {
                return glyphTypeface;
            }

            // The platform can list a font file at a weight the file does not declare, so a face is only
            // the answer for the key when both agree.
            if (glyphTypeface.ToFontCollectionKey() == key && glyphTypeface.PlatformTypeface.Weight == key.Weight)
            {
                return glyphTypeface;
            }

            if (TryMatchCharacterFromPlatform(codepoint, key, familyName, culture, out var platformMatch) &&
                platformMatch.CharacterToGlyphMap.ContainsGlyph(codepoint, allowSymbolAlias && IsOfFamily(platformMatch, familyName)) &&
                CanShape(platformMatch, shapingScript))
            {
                if (IsOfFamily(platformMatch, familyName))
                {
                    TryAddGlyphTypeface(familyName, key, platformMatch);
                }

                return platformMatch;
            }

            return glyphTypeface;
        }

        /// <summary>
        /// Gets whether a face belongs to a family, by the family name the platform matched it in or
        /// the one it resolves under in this collection. A face such as Arial Black reports its own
        /// family name while the platform lists it in the Arial family.
        /// </summary>
        private bool IsOfFamily(GlyphTypeface glyphTypeface, string familyName)
            => string.Equals(glyphTypeface.PlatformTypeface.FamilyName, familyName, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(GetResolvableFamilyName(glyphTypeface), familyName, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Picks a variant of the family that both is close to the requested key and actually maps
        /// the requested codepoint. Falls back through the existing weight/stretch search but
        /// filters every candidate through the font's character-to-glyph map.
        /// </summary>
        // A candidate satisfies a shaping-capability constraint when it can shape the requested
        // script; Script.Unknown means no constraint (the historical, unconstrained behaviour).
        private static bool CanShape(GlyphTypeface glyphTypeface, Script shapingScript)
            => shapingScript == Script.Unknown || glyphTypeface.CanShapeScript(shapingScript);

        private static bool TryGetCoveringMatch(
            ConcurrentDictionary<FontCollectionKey, GlyphTypeface?> glyphTypefaces,
            FontCollectionKey key,
            int codepoint,
            bool isLastResort,
            Script shapingScript,
            bool allowSymbolAlias,
            [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            // Exact key first.
            if (glyphTypefaces.TryGetValue(key, out glyphTypeface) &&
                glyphTypeface != null &&
                glyphTypeface.IsLastResort == isLastResort &&
                glyphTypeface.CharacterToGlyphMap.ContainsGlyph(codepoint, allowSymbolAlias) &&
                CanShape(glyphTypeface, shapingScript))
            {
                return true;
            }

            GlyphTypeface? coveringNearest = null;
            int coveringDistance = int.MaxValue;

            var keys = glyphTypefaces.Keys.ToArray();

            Array.Sort(keys);

            foreach (var candidateKey in keys)
            {
                if (!glyphTypefaces.TryGetValue(candidateKey, out var candidate) ||
                    candidate == null ||
                    candidate.IsLastResort != isLastResort)
                {
                    continue;
                }

                if (!candidate.CharacterToGlyphMap.ContainsGlyph(codepoint, allowSymbolAlias) ||
                    !CanShape(candidate, shapingScript))
                {
                    continue;
                }

                var distance = KeyDistance(candidateKey, key);

                if (distance < coveringDistance)
                {
                    coveringDistance = distance;
                    coveringNearest = candidate;
                }
            }

            glyphTypeface = coveringNearest;

            return glyphTypeface != null;
        }

        private static int KeyDistance(FontCollectionKey a, FontCollectionKey b)
        {
            var weightDelta = (int)a.Weight - (int)b.Weight;

            if (weightDelta < 0)
            {
                weightDelta = -weightDelta;
            }

            var stretchDelta = (int)a.Stretch - (int)b.Stretch;

            if (stretchDelta < 0)
            {
                stretchDelta = -stretchDelta;
            }

            var styleDelta = a.Style == b.Style ? 0 : 1;

            return weightDelta + stretchDelta * 100 + styleDelta * 10_000;
        }

        public virtual bool TryCreateSyntheticGlyphTypeface(
            GlyphTypeface glyphTypeface,
            FontStyle style,
            FontWeight weight,
            FontStretch stretch,
            [NotNullWhen(true)] out GlyphTypeface? syntheticGlyphTypeface)
        {
            syntheticGlyphTypeface = null;

            //Source family should be present in the cache.
            if (!_glyphTypefaceCache.TryGetValue(glyphTypeface.FamilyName, out var glyphTypefaces))
            {
                return false;
            }

            var key = new FontCollectionKey(style, weight, stretch);

            var currentKey = glyphTypeface.ToFontCollectionKey();
                
            if (currentKey == key)
            {
                return false;
            }

            var fontSimulations = FontSimulations.None;

            // Any slanted face, italic or oblique, satisfies a slanted request, and slanting it again
            // would draw it at twice the angle. The platform can know a face is slanted when its font
            // file does not say so, as CoreText does from a face's traits.
            if (style != FontStyle.Normal && glyphTypeface.Style == FontStyle.Normal &&
                glyphTypeface.PlatformTypeface.Style == FontStyle.Normal)
            {
                fontSimulations |= FontSimulations.Oblique;
            }

            if ((int)weight >= 600 && glyphTypeface.Weight < weight)
            {
                fontSimulations |= FontSimulations.Bold;
            }

            if (fontSimulations == FontSimulations.None)
            {
                return false;
            }

            // A simulated variant is a second view of the source's own typeface, so it keeps the
            // source's simulations the request still needs: a Bold Italic made from a simulated Bold
            // stays bold, while an upright Black made from a simulated Bold Italic drops the slant.
            var simulator = glyphTypeface.PlatformTypeface as IPlatformTypefaceSimulator;

            if (simulator is not null)
            {
                var requested = FontSimulations.None;

                if (weight >= FontWeight.SemiBold)
                {
                    requested |= FontSimulations.Bold;
                }

                if (style != FontStyle.Normal)
                {
                    requested |= FontSimulations.Oblique;
                }

                fontSimulations |= glyphTypeface.PlatformTypeface.FontSimulations & requested;
            }

            // A synthetic for this key may already be cached under the source family, reached
            // through another of its names or by another thread. Building a second one copies the
            // whole font file through TryGetStream, then loses the slot below to the instance
            // already there, so nothing caches it, nothing disposes it, and its native typeface is
            // never released.
            if (glyphTypefaces.TryGetValue(key, out var cachedGlyphTypeface) &&
                cachedGlyphTypeface is not null &&
                cachedGlyphTypeface.FontSimulations == fontSimulations)
            {
                syntheticGlyphTypeface = cachedGlyphTypeface;

                return true;
            }

            if (simulator is not null)
            {
                // The platform typeface decides which simulations its face takes. A variant it refuses
                // is not built from a copy of the font file either: the caller uses the source face as
                // it is.
                if (!simulator.TryCreateSimulatedTypeface(fontSimulations, style, weight, stretch,
                        out var simulatedTypeface))
                {
                    return false;
                }

                syntheticGlyphTypeface = GlyphTypeface.TryCreate(simulatedTypeface, fontSimulations);

                if (syntheticGlyphTypeface is null)
                    return false;

                AddSyntheticGlyphTypeface(glyphTypeface, key, syntheticGlyphTypeface);

                return true;
            }

            // Without a variant from the platform typeface, the synthetic face is built from a copy
            // of the whole font file.
            if (glyphTypeface.PlatformTypeface.TryGetStream(out var stream))
            {
                using (stream)
                {
                    if (_fontManagerImpl.TryCreateGlyphTypeface(stream, fontSimulations, out var platformTypeface))
                    {
                        syntheticGlyphTypeface = GlyphTypeface.TryCreate(platformTypeface, fontSimulations);
                        if (syntheticGlyphTypeface is null)
                            return false;

                        AddSyntheticGlyphTypeface(glyphTypeface, key, syntheticGlyphTypeface);

                        return true;
                    }

                    return false;
                }
            }

            return false;
        }

        private void AddSyntheticGlyphTypeface(GlyphTypeface source, FontCollectionKey key, GlyphTypeface synthetic)
        {
            //Add the TypographicFamilyName to the cache
            if (!string.IsNullOrEmpty(source.TypographicFamilyName))
            {
                TryAddGlyphTypeface(source.TypographicFamilyName, key, synthetic);
            }

            foreach (var kvp in source.FamilyNames)
            {
                TryAddGlyphTypeface(kvp.Value, key, synthetic);
            }
        }

        public IEnumerator<FontFamily> GetEnumerator() => ((IEnumerable<FontFamily>)_fontFamilies).GetEnumerator();

        public virtual bool TryGetGlyphTypeface(string familyName, FontStyle style, FontWeight weight,
                    FontStretch stretch, [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            var typeface = new Typeface(familyName, style, weight, stretch).Normalize(out familyName);

            var key = typeface.ToFontCollectionKey();

            return TryGetGlyphTypeface(familyName, key, allowNearestMatch: true, out glyphTypeface);
        }

        public virtual bool TryGetFamilyTypefaces(string familyName, [NotNullWhen(true)] out IReadOnlyList<Typeface>? familyTypefaces)
        {
            familyTypefaces = null;

            if (_glyphTypefaceCache.TryGetValue(familyName, out var glyphTypefaces))
            {
                // Take a snapshot of the entries to avoid issues with concurrent modifications
                var entries = glyphTypefaces.ToArray();

                var typefaces = new Typeface[entries.Length];

                for (var i = 0; i < entries.Length; i++)
                {
                    var key = entries[i].Key;

                    typefaces[i] = new Typeface(new FontFamily(Key + "#" + familyName), key.Style, key.Weight, key.Stretch);
                }

                familyTypefaces = typefaces;

                return true;
            }

            return false;
        }

        public bool TryGetNearestMatch(string familyName, FontStyle style, FontWeight weight, FontStretch stretch, [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            if (!_glyphTypefaceCache.TryGetValue(familyName, out var glyphTypefaces))
            {
                glyphTypeface = null;

                return false;
            }

            var key = new FontCollectionKey { Style = style, Weight = weight, Stretch = stretch };

            return TryGetNearestMatch(glyphTypefaces, key, out glyphTypeface);
        }

        /// <summary>
        /// Attempts to add the specified <see cref="GlyphTypeface"/> to the font collection.
        /// </summary>
        /// <remarks>This method checks the <see cref="GlyphTypeface.FamilyName"/> and, if applicable,
        /// the typographic family name and other family names provided by the <see cref="GlyphTypeface"/> interface.
        /// If any of these names can be associated with the glyph typeface, the typeface is added to the collection.
        /// The method ensures that duplicate entries are not added.</remarks>
        /// <param name="glyphTypeface">The glyph typeface to add. Must not be <see langword="null"/> and must have a non-empty <see
        /// cref="GlyphTypeface.FamilyName"/>.</param>
        /// <returns><see langword="true"/> if the glyph typeface was successfully added to the collection; otherwise, <see
        /// langword="false"/>.</returns>
        public bool TryAddGlyphTypeface(GlyphTypeface glyphTypeface)
        {
            var key = glyphTypeface.ToFontCollectionKey();

            return TryAddGlyphTypeface(glyphTypeface, key);
        }

        /// <summary>
        /// Attempts to add the specified glyph typeface to the collection using the provided key.
        /// </summary>
        /// <remarks>The method adds the glyph typeface using both its typographic family name and all
        /// available family names. If the glyph typeface or its family name is invalid, the method returns false and
        /// does not add the typeface.</remarks>
        /// <param name="glyphTypeface">The glyph typeface to add. Cannot be null, and its FamilyName property must not be null or empty.</param>
        /// <param name="key">The key that identifies the font collection to which the glyph typeface will be added.</param>
        /// <returns>true if the glyph typeface was successfully added to the collection; otherwise, false.</returns>
        public bool TryAddGlyphTypeface(GlyphTypeface glyphTypeface, FontCollectionKey key)
        {
            if (glyphTypeface == null || string.IsNullOrEmpty(glyphTypeface.FamilyName))
            {
                return false;
            }

            var result = false;

            //Add the TypographicFamilyName to the cache
            if (!string.IsNullOrEmpty(glyphTypeface.TypographicFamilyName))
            {
                if (TryAddGlyphTypeface(glyphTypeface.TypographicFamilyName, key, glyphTypeface))
                {
                    result = true;
                }
            }

            foreach (var kvp in glyphTypeface.FamilyNames)
            {
                if (TryAddGlyphTypeface(kvp.Value, key, glyphTypeface))
                {
                    result = true;
                }
            }

            return result;
        }

        /// <summary>
        /// Attempts to add a glyph typeface from the specified font stream.
        /// </summary>
        /// <remarks>The method first attempts to create a glyph typeface from the provided font stream.
        /// If successful, it adds the created glyph typeface to the collection.</remarks>
        /// <param name="stream">The font stream containing the font data. The stream must be readable and positioned at the beginning of the
        /// font data.</param>
        /// <param name="glyphTypeface">When this method returns, contains the created <see cref="GlyphTypeface"/> instance if the operation
        /// succeeds; otherwise, <see langword="null"/>.</param>
        /// <returns><see langword="true"/> if the glyph typeface was successfully created and added; otherwise, <see
        /// langword="false"/>.</returns>
        public bool TryAddGlyphTypeface(Stream stream, [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            if (!_fontManagerImpl.TryCreateGlyphTypeface(stream, FontSimulations.None, out var platformTypeface))
            {
                glyphTypeface = null;
                return false;
            }

            glyphTypeface = GlyphTypeface.TryCreate(platformTypeface);
            return glyphTypeface is not null && TryAddGlyphTypeface(glyphTypeface);
        }

        /// <summary>
        /// Attempts to add a font source to the font collection.
        /// </summary>
        /// <remarks>This method processes the specified font source and attempts to load all available
        /// fonts from it.  Fonts are added to the collection based on their family name and typographic family name (if
        /// available). If the <paramref name="source"/> is <see langword="null"/>, the method returns <see
        /// langword="false"/>.</remarks>
        /// <param name="source">The URI of the font source to add. This can be a file path, a resource URI, or another valid font source
        /// URI.</param>
        /// <returns><see langword="true"/> if at least one font from the specified source was successfully added to the font
        /// collection;  otherwise, <see langword="false"/>.</returns>
        public bool TryAddFontSource(Uri source)
        {
            if (source is null)
            {
                return false;
            }

            var result = false;

            switch (source.Scheme)
            {
                case "avares":
                case "resm":
                    {
                        var fontAssets = FontFamilyLoader.LoadFontAssets(source);

                        foreach (var fontAsset in fontAssets)
                        {
                            var stream = _assetLoader.Open(fontAsset);

                            if (!_fontManagerImpl.TryCreateGlyphTypeface(stream, FontSimulations.None, out var platformTypeface) ||
                                GlyphTypeface.TryCreate(platformTypeface) is not { } glyphTypeface)
                            {
                                continue;
                            }

                            var key = glyphTypeface.ToFontCollectionKey();

                            //Add TypographicFamilyName to the cache
                            if (!string.IsNullOrEmpty(glyphTypeface.TypographicFamilyName))
                            {
                                if (TryAddGlyphTypeface(glyphTypeface.TypographicFamilyName, key, glyphTypeface))
                                {
                                    result = true;
                                }
                            }

                            if (TryAddGlyphTypeface(glyphTypeface.FamilyName, key, glyphTypeface))
                            {
                                result = true;
                            }
                        }

                        break;
                    }
                case "file":
                    {
                        // If the path is a file, load the font file directly
                        if (FontFamilyLoader.IsFontSource(source))
                        {
                            if (!File.Exists(source.LocalPath))
                            {
                                return false;
                            }

                            using var stream = File.OpenRead(source.LocalPath);

                            if (_fontManagerImpl.TryCreateGlyphTypeface(stream, FontSimulations.None, out var platformTypeface) &&
                                GlyphTypeface.TryCreate(platformTypeface) is { } glyphTypeface &&
                                TryAddGlyphTypeface(glyphTypeface))
                            {
                                result = true;
                            }
                        }
                        // If the path is a directory, load all font files from that directory
                        else
                        {
                            if (!Directory.Exists(source.LocalPath))
                            {
                                return false;
                            }

                            foreach (var file in Directory.EnumerateFiles(source.LocalPath))
                            {
                                if (FontFamilyLoader.IsFontFile(file))
                                {
                                    using var stream = File.OpenRead(file);

                                    if (_fontManagerImpl.TryCreateGlyphTypeface(stream, FontSimulations.None, out var platformTypeface) &&
                                        GlyphTypeface.TryCreate(platformTypeface) is { } glyphTypeface &&
                                        TryAddGlyphTypeface(glyphTypeface))
                                    {
                                        result = true;
                                    }
                                }
                            }
                        }

                        break;
                    }
                default:
                    //Unsupported scheme
                    return false;
            }

            return result;
        }

        /// <summary>
        /// Inserts the specified font family into the internal collection, maintaining the collection in sorted order
        /// by font family name.
        /// </summary>
        /// <remarks>If a font family with the same name already exists in the collection, the new
        /// instance will be inserted alongside it. The collection remains sorted after insertion.</remarks>
        /// <param name="fontFamily">The font family to add to the collection. Cannot be null.</param>
        protected void AddFontFamily(FontFamily fontFamily)
        {
            if (fontFamily == null)
            {
                throw new ArgumentNullException(nameof(fontFamily));
            }

            lock (_fontFamiliesLock)
            {
                var current = _fontFamilies;
                int index = Array.BinarySearch(current, fontFamily, FontFamilyNameComparer);

                // If an existing family with the same name is present, do nothing
                if (index >= 0)
                {
                    // BinarySearch found an equal entry, so avoid
                    // allocating a new array and inserting a duplicate.
                    return;
                }

                index = ~index;

                var copy = new FontFamily[current.Length + 1];

                if (index > 0)
                {
                    Array.Copy(current, 0, copy, 0, index);
                }

                copy[index] = fontFamily;

                if (index < current.Length)
                {
                    Array.Copy(current, index, copy, index + 1, current.Length - index);
                }

                // Publish new array for readers
                _fontFamilies = copy;
            }
        }

        /// <summary>
        /// Attempts to retrieve a glyph typeface that matches the specified font family name and font collection key.
        /// </summary>
        /// <remarks>This method performs a binary search to locate font families with names that match
        /// the specified <paramref name="familyName"/>. If multiple matches are found, the method iterates over them to
        /// find the best match based on the provided <paramref name="key"/>.</remarks>
        /// <param name="familyName">The name of the font family to search for. This parameter is case-insensitive.</param>
        /// <param name="key">The key representing the desired font collection attributes.</param>
        /// <param name="allowNearestMatch">Whether to allow a nearest match (as opposed to only an exact match).</param>
        /// <param name="glyphTypeface">When this method returns, contains the matching <see cref="GlyphTypeface"/> if a match is found; otherwise,
        /// <see langword="null"/>.</param>
        /// <returns><see langword="true"/> if a matching glyph typeface is found; otherwise, <see langword="false"/>.</returns>
        protected bool TryGetGlyphTypeface(
            string familyName,
            FontCollectionKey key,
            bool allowNearestMatch,
            [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            glyphTypeface = null;

            if (_glyphTypefaceCache.TryGetValue(familyName, out var glyphTypefaces))
            {
                if (TryGetMatch(glyphTypefaces, key, allowNearestMatch, out glyphTypeface, out var isNearestMatch))
                {
                    var matchedKey = glyphTypeface.ToFontCollectionKey();

                    if (isNearestMatch && matchedKey != key)
                    {
                        if (TryCreateSyntheticGlyphTypeface(glyphTypeface, key.Style, key.Weight, key.Stretch, out var syntheticGlyphTypeface))
                        {
                            glyphTypeface = syntheticGlyphTypeface;
                        }

                        // TryCreateSyntheticGlyphTypeface registers the synthetic only under the
                        // source font's own family names, so a request arriving through a different
                        // name would otherwise miss the cache and re-synthesise on every call,
                        // copying the whole font file each time.
                        TryAddGlyphTypeface(familyName, key, glyphTypeface);
                    }

                    return true;
                }
            }

            // Binary search for the first possible prefix match using the snapshot array
            var snapshot = _fontFamilies;
            int left = 0;
            int right = snapshot.Length - 1;
            int firstMatch = -1;

            while (left <= right)
            {
                int mid = (left + right) / 2;

                var compare = string.Compare(snapshot[mid].Name, familyName, StringComparison.OrdinalIgnoreCase);

                // If the current name is lexicographically less than the search name, move right
                if (compare < 0)
                {
                    left = mid + 1;
                }
                else if (compare == 0)
                {
                    // Exact match found in snapshot. Use the exact family name for lookup
                    if (_glyphTypefaceCache.TryGetValue(snapshot[mid].Name, out var exactGlyphTypefaces) &&
                        TryGetMatch(exactGlyphTypefaces, key, allowNearestMatch, out glyphTypeface, out _))
                    {
                        return true;
                    }

                    // Exact family present but no matching typeface found.
                    return false;
                }
                else
                {
                    // Only check for prefix when snapshot[mid].Name is > familyName. This
                    // avoids the more expensive StartsWith call for names that are definitely
                    // ordered before the search term.
                    if (snapshot[mid].Name.StartsWith(familyName, StringComparison.OrdinalIgnoreCase))
                    {
                        firstMatch = mid;
                        right = mid - 1; // Continue searching to the left for the first match
                    }
                    else
                    {
                        right = mid - 1;
                    }
                }
            }

            if (firstMatch != -1)
            {
                // Iterate over all consecutive prefix matches
                for (int i = firstMatch; i < snapshot.Length; i++)
                {
                    var fontFamily = snapshot[i];

                    if (!fontFamily.Name.StartsWith(familyName, StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }

                    if (_glyphTypefaceCache.TryGetValue(fontFamily.Name, out glyphTypefaces) &&
                        TryGetMatch(glyphTypefaces, key, allowNearestMatch, out glyphTypeface, out _))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool TryGetMatch(
            IDictionary<FontCollectionKey, GlyphTypeface?> glyphTypefaces,
            FontCollectionKey key,
            bool allowNearestMatch,
            [NotNullWhen(true)] out GlyphTypeface? glyphTypeface,
            out bool isNearestMatch)
        {
            if (glyphTypefaces.TryGetValue(key, out glyphTypeface) && glyphTypeface is not null)
            {
                isNearestMatch = false;
                return true;
            }

            if (allowNearestMatch && TryGetNearestMatch(glyphTypefaces, key, out glyphTypeface))
            {
                isNearestMatch = true;
                return true;
            }

            isNearestMatch = false;
            return false;
        }

        /// <summary>
        /// Attempts to retrieve the nearest matching <see cref="GlyphTypeface"/> for the specified font key from the
        /// provided collection of glyph typefaces.
        /// </summary>
        /// <remarks>This method attempts to find the best match for the specified font key by considering
        /// various fallback strategies, such as normalizing the font style, stretch, and weight.
        /// If no suitable match is found, the method will return the first available non-null <see cref="GlyphTypeface"/> from the
        /// collection, if any.</remarks>
        /// <param name="glyphTypefaces">A collection of glyph typefaces, indexed by <see cref="FontCollectionKey"/>.</param>
        /// <param name="key">The <see cref="FontCollectionKey"/> representing the desired font attributes.</param>
        /// <param name="glyphTypeface">When this method returns, contains the <see cref="GlyphTypeface"/> that most closely matches the specified
        /// key, if a match is found; otherwise, <see langword="null"/>.</param>
        /// <returns><see langword="true"/> if a matching <see cref="GlyphTypeface"/> is found; otherwise, <see
        /// langword="false"/>.</returns>
        protected bool TryGetNearestMatch(IDictionary<FontCollectionKey, GlyphTypeface?> glyphTypefaces,
            FontCollectionKey key, [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            return TryGetNearestMatchCore(glyphTypefaces, key, isLastResort: false, out glyphTypeface)
                || TryGetNearestMatchCore(glyphTypefaces, key, isLastResort: true, out glyphTypeface);
        }

        private static bool TryGetNearestMatchCore(
            IDictionary<FontCollectionKey, GlyphTypeface?> glyphTypefaces,
            FontCollectionKey key,
            bool isLastResort,
            [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            if (glyphTypefaces.TryGetValue(key, out glyphTypeface) &&
                glyphTypeface != null &&
                glyphTypeface.IsLastResort == isLastResort)
            {
                return true;
            }

            if (key.Style != FontStyle.Normal)
            {
                key = key with { Style = FontStyle.Normal };
            }

            if (key.Stretch != FontStretch.Normal)
            {
                if (TryFindStretchFallback(glyphTypefaces, key, isLastResort, out glyphTypeface))
                {
                    return true;
                }

                if (key.Weight != FontWeight.Normal)
                {
                    if (TryFindStretchFallback(glyphTypefaces, key with { Weight = FontWeight.Normal }, isLastResort, out glyphTypeface))
                    {
                        return true;
                    }
                }

                key = key with { Stretch = FontStretch.Normal };
            }

            if (TryFindWeightFallback(glyphTypefaces, key, isLastResort, out glyphTypeface))
            {
                return true;
            }

            if (TryFindStretchFallback(glyphTypefaces, key, isLastResort, out glyphTypeface))
            {
                return true;
            }

            //Take the first glyph typeface we can find.
            foreach (var typeface in glyphTypefaces.Values)
            {
                if (typeface != null && isLastResort == typeface.IsLastResort)
                {
                    glyphTypeface = typeface;

                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Attempts to add a glyph typeface to the cache for the specified font family and key.
        /// </summary>
        /// <remarks>If the specified font family does not exist in the cache, it is added along with the
        /// glyph typeface. The method ensures that the font family is inserted in a sorted order within the internal
        /// collection.</remarks>
        /// <param name="familyName">The name of the font family to which the glyph typeface belongs. Cannot be null or empty.</param>
        /// <param name="key">The key associated with the glyph typeface in the cache.</param>
        /// <param name="glyphTypeface">The glyph typeface to add to the cache. Can be null.</param>
        /// <returns><see langword="true"/> if the glyph typeface was successfully added to the cache; otherwise, <see
        /// langword="false"/>.</returns>
        protected bool TryAddGlyphTypeface(string familyName, FontCollectionKey key, GlyphTypeface? glyphTypeface)
        {
            if (string.IsNullOrEmpty(familyName))
            {
                return false;
            }

            // Check if the family already exists
            if (_glyphTypefaceCache.TryGetValue(familyName, out var glyphTypefaces))
            {
                if (glyphTypefaces.TryGetValue(key, out var existing))
                {
                    if (ReferenceEquals(existing, glyphTypeface) || (existing is null && glyphTypeface is null))
                    {
                        return true;
                    }

                    return false;
                }

                return glyphTypefaces.TryAdd(key, glyphTypeface);
            }

            // Family doesn't exist yet. Create a new dictionary instance and try to install it.
            var newDict = new ConcurrentDictionary<FontCollectionKey, GlyphTypeface?>();

            // GetOrAdd will return the instance that ended up in the dictionary. If it's our
            // newDict instance then we won the race to add the family and should publish it.
            var dict = _glyphTypefaceCache.GetOrAdd(familyName, newDict);

            if (ReferenceEquals(dict, newDict))
            {
                // We successfully installed the dictionary; publish the FontFamily once.
                var fontFamily = CreateFontFamily(familyName);

                // Add the font family to the sorted array
                AddFontFamily(fontFamily);
            }

            // Add or compare the glyphTypeface in the resulting dictionary.
            if (dict.TryGetValue(key, out var existingAfter))
            {
                if (ReferenceEquals(existingAfter, glyphTypeface) || (existingAfter is null && glyphTypeface is null))
                {
                    return true;
                }

                return false;
            }

            return dict.TryAdd(key, glyphTypeface);
        }

        /// <summary>
        /// Attempts to locate a fallback glyph typeface with a similar font stretch to the specified key within the
        /// provided collection.
        /// </summary>
        /// <remarks>The search prioritizes font stretches closest to the requested value, expanding
        /// outward until a match is found or all options are exhausted.</remarks>
        /// <param name="glyphTypefaces">A dictionary mapping font collection keys to their corresponding glyph typefaces. Used as the source for
        /// searching fallback typefaces.</param>
        /// <param name="key">The font collection key specifying the desired font stretch and other font attributes to match.</param>
        /// <param name="isLastResort">Whether to match last resort fonts.</param>
        /// <param name="glyphTypeface">When this method returns, contains the found glyph typeface with a similar stretch if one exists; otherwise,
        /// null.</param>
        /// <returns>true if a suitable fallback glyph typeface is found; otherwise, false.</returns>
        private static bool TryFindStretchFallback(
           IDictionary<FontCollectionKey, GlyphTypeface?> glyphTypefaces,
           FontCollectionKey key,
           bool isLastResort,
           [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            glyphTypeface = null;

            var stretch = (int)key.Stretch;

            if (stretch < 5)
            {
                for (var i = 0; stretch + i < 9; i++)
                {
                    if (TryGetWithStretch(stretch + i, out glyphTypeface))
                    {
                        return true;
                    }
                }
            }
            else
            {
                for (var i = 0; stretch - i > 1; i++)
                {
                    if (TryGetWithStretch(stretch - i, out glyphTypeface))
                    {
                        return true;
                    }
                }
            }

            bool TryGetWithStretch(int effectiveStretch, [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
                => glyphTypefaces.TryGetValue(key with { Stretch = (FontStretch)effectiveStretch }, out glyphTypeface) &&
                   glyphTypeface != null &&
                   glyphTypeface.IsLastResort == isLastResort;

            return false;
        }

        /// <summary>
        /// Attempts to locate a fallback glyph typeface in the specified collection that closely matches the weight of
        /// the provided key.
        /// </summary>
        /// <remarks>The method searches for the closest available weight to the requested value,
        /// considering both lighter and heavier alternatives within the collection. If no exact match is found, it
        /// progressively searches for the nearest available weight in both directions.</remarks>
        /// <param name="glyphTypefaces">A dictionary mapping font collection keys to glyph typeface instances. The method searches this collection
        /// for a suitable fallback.</param>
        /// <param name="key">The font collection key specifying the desired font attributes, including weight, for which a fallback glyph
        /// typeface is sought.</param>
        /// <param name="isLastResort">Whether to match last resort fonts.</param>
        /// <param name="glyphTypeface">When this method returns, contains the matching glyph typeface if a suitable fallback is found; otherwise,
        /// null.</param>
        /// <returns>true if a fallback glyph typeface matching the requested weight is found; otherwise, false.</returns>
        private static bool TryFindWeightFallback(
            IDictionary<FontCollectionKey, GlyphTypeface?> glyphTypefaces,
            FontCollectionKey key,
            bool isLastResort,
            [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
        {
            glyphTypeface = null;
            var weight = (int)key.Weight;

            //If the target weight given is between 400 and 500 inclusive
            if (weight >= 400 && weight <= 500)
            {
                //Look for available weights between the target and 500, in ascending order.
                for (var i = 0; weight + i <= 500; i += 50)
                {
                    if (TryGetWithWeight(weight + i, out glyphTypeface))
                    {
                        return true;
                    }
                }

                //If no match is found, look for available weights less than the target, in descending order.
                for (var i = 0; weight - i >= 100; i += 50)
                {
                    if (TryGetWithWeight(weight - i, out glyphTypeface))
                    {
                        return true;
                    }
                }

                //If no match is found, look for available weights greater than 500, in ascending order.
                for (var i = 0; weight + i <= 900; i += 50)
                {
                    if (TryGetWithWeight(weight + i, out glyphTypeface))
                    {
                        return true;
                    }
                }
            }

            //If a weight less than 400 is given, look for available weights less than the target, in descending order.
            if (weight < 400)
            {
                for (var i = 0; weight - i >= 100; i += 50)
                {
                    if (TryGetWithWeight(weight - i, out glyphTypeface))
                    {
                        return true;
                    }
                }

                //If no match is found, look for available weights less than the target, in descending order.
                for (var i = 0; weight + i <= 900; i += 50)
                {
                    if (TryGetWithWeight(weight + i, out glyphTypeface))
                    {
                        return true;
                    }
                }
            }

            //If a weight greater than 500 is given, look for available weights greater than the target, in ascending order.
            if (weight > 500)
            {
                for (var i = 0; weight + i <= 900; i += 50)
                {
                    if (TryGetWithWeight(weight + i, out glyphTypeface))
                    {
                        return true;
                    }
                }

                //If no match is found, look for available weights less than the target, in descending order.
                for (var i = 0; weight - i >= 100; i += 50)
                {
                    if (TryGetWithWeight(weight - i, out glyphTypeface))
                    {
                        return true;
                    }
                }
            }

            return false;

            bool TryGetWithWeight(int effectiveWeight, [NotNullWhen(true)] out GlyphTypeface? glyphTypeface)
                => glyphTypefaces.TryGetValue(key with { Weight = (FontWeight)effectiveWeight }, out glyphTypeface) &&
                   glyphTypeface != null &&
                   glyphTypeface.IsLastResort == isLastResort;
        }

        void IDisposable.Dispose()
        {
            foreach (var glyphTypefaces in _glyphTypefaceCache.Values)
            {
                foreach (var pair in glyphTypefaces)
                {
                    pair.Value?.Dispose();
                }
            }

            GC.SuppressFinalize(this);
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
