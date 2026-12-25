using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using static System.Char;

namespace Avalonia.Utilities
{
    internal ref struct SpanStringTokenizer
    {
        private const char DefaultSeparatorChar = ',';

        private readonly ReadOnlySpan<char> _s;
        private readonly int _length;
        private readonly char _separator;
        private readonly string? _exceptionMessage;
        private readonly IFormatProvider _formatProvider;
        private int _index;
        private int _tokenIndex;
        private int _tokenLength;
        private bool _isMalformed;

        public SpanStringTokenizer(string s, IFormatProvider formatProvider, string? exceptionMessage = null)
            : this(s.AsSpan(), GetSeparatorFromFormatProvider(formatProvider), exceptionMessage)
        {
            _formatProvider = formatProvider;
        }

        public SpanStringTokenizer(string s, char separator = DefaultSeparatorChar, string? exceptionMessage = null)
            : this(s.AsSpan(), separator, exceptionMessage)
        {
        }

        public SpanStringTokenizer(ReadOnlySpan<char> s, IFormatProvider formatProvider, string? exceptionMessage = null)
            : this(s, GetSeparatorFromFormatProvider(formatProvider), exceptionMessage)
        {
            _formatProvider = formatProvider;
        }

        public SpanStringTokenizer(ReadOnlySpan<char> s, char separator = DefaultSeparatorChar, string? exceptionMessage = null)
        {
            _s = s;
            _length = s.Length;
            _separator = separator;
            _exceptionMessage = exceptionMessage;
            _formatProvider = CultureInfo.InvariantCulture;
            _index = 0;
            _tokenIndex = -1;
            _tokenLength = 0;
            _isMalformed = false;

            while (_index < _length && IsWhiteSpace(_s[_index]))
            {
                _index++;
            }
        }

        public int CurrentTokenIndex => _tokenIndex;

        public string? CurrentToken => _tokenIndex < 0 ? null : _s.Slice(_tokenIndex, _tokenLength).ToString();

        public ReadOnlySpan<char> CurrentTokenSpan => _tokenIndex < 0 ? ReadOnlySpan<char>.Empty : _s.Slice(_tokenIndex, _tokenLength);

        /// <summary>
        /// Gets whether the whole string was read without malformed input.
        /// </summary>
        public bool IsCompleted => !_isMalformed && _index == _length;

        /// <summary>
        /// Reads the next token without throwing.
        /// Returns false at the end or at malformed input; <see cref="IsCompleted"/> tells them apart.
        /// </summary>
        public bool TryReadNext(out ReadOnlySpan<char> token)
        {
            var success = TryReadTokenCore(_separator);
            token = CurrentTokenSpan;
            return success;
        }

        /// <summary>
        /// Reads the next token as a double. A non-number counts as malformed input.
        /// </summary>
        public bool TryReadNextDouble(out double result)
        {
            if (!TryReadNext(out var token))
            {
                result = 0;
                return false;
            }

            _isMalformed = !SpanHelpers.TryParseDouble(token, NumberStyles.Float, _formatProvider, out result);
            return !_isMalformed;
        }

        /// <summary>
        /// Reads the next token as an integer. A non-integer counts as malformed input.
        /// </summary>
        public bool TryReadNextInt32(out int result)
        {
            if (!TryReadNext(out var token))
            {
                result = 0;
                return false;
            }

            _isMalformed = !SpanHelpers.TryParseInt(token, NumberStyles.Integer, _formatProvider, out result);
            return !_isMalformed;
        }

        public void Dispose()
        {
            if (_index != _length)
            {
                throw GetFormatException();
            }
        }

        public bool TryReadInt32(out Int32 result, char? separator = null)
        {
            if (TryReadSpan(out var stringResult, separator) &&
                SpanHelpers.TryParseInt(stringResult, NumberStyles.Integer, _formatProvider, out result))
            {
                return true;
            }
            else
            {
                result = default;
                return false;
            }
        }

        public int ReadInt32(char? separator = null)
        {
            if (!TryReadInt32(out var result, separator))
            {
                throw GetFormatException();
            }

            return result;
        }

        public bool TryReadDouble(out double result, char? separator = null)
        {
            if (TryReadSpan(out var stringResult, separator) &&
                SpanHelpers.TryParseDouble(stringResult, NumberStyles.Float, _formatProvider, out result))
            {
                return true;
            }
            else
            {
                result = default;
                return false;
            }
        }

        public double ReadDouble(char? separator = null)
        {
            if (!TryReadDouble(out var result, separator))
            {
                throw GetFormatException();
            }

            return result;
        }

        public bool TryReadString([NotNull] out string result, char? separator = null)
        {
            var success = TryReadToken(separator ?? _separator);
            result = CurrentTokenSpan.ToString();
            return success;
        }

        public string ReadString(char? separator = null)
        {
            if (!TryReadString(out var result, separator))
            {
                throw GetFormatException();
            }

            return result;
        }

        public bool TryReadSpan(out ReadOnlySpan<char> result, char? separator = null)
        {
            var success = TryReadToken(separator ?? _separator);
            result = CurrentTokenSpan;
            return success;
        }

        public ReadOnlySpan<char> ReadSpan(char? separator = null)
        {
            if (!TryReadSpan(out var result, separator))
            {
                throw GetFormatException();
            }

            return result;
        }

        private bool TryReadToken(char separator)
        {
            if (TryReadTokenCore(separator))
            {
                return true;
            }

            return _isMalformed ? throw GetFormatException() : false;
        }

        private bool TryReadTokenCore(char separator)
        {
            _tokenIndex = -1;

            if (_isMalformed || _index >= _length)
            {
                return false;
            }

            var c = _s[_index];

            var index = _index;
            var length = 0;

            while (_index < _length)
            {
                c = _s[_index];

                if (IsWhiteSpace(c) || c == separator)
                {
                    break;
                }

                _index++;
                length++;
            }

            if (!TrySkipToNextToken(separator) || length < 1)
            {
                _isMalformed = true;
                return false;
            }

            _tokenIndex = index;
            _tokenLength = length;

            return true;
        }

        private bool TrySkipToNextToken(char separator)
        {
            if (_index < _length)
            {
                var c = _s[_index];

                if (c != separator && !IsWhiteSpace(c))
                {
                    return false;
                }

                var length = 0;

                while (_index < _length)
                {
                    c = _s[_index];

                    if (c == separator)
                    {
                        length++;
                        _index++;

                        if (length > 1)
                        {
                            return false;
                        }
                    }
                    else
                    {
                        if (!IsWhiteSpace(c))
                        {
                            break;
                        }

                        _index++;
                    }
                }

                if (length > 0 && _index >= _length)
                {
                    return false;
                }
            }

            return true;
        }

        private FormatException GetFormatException() =>
            _exceptionMessage != null ? new FormatException(_exceptionMessage) : new FormatException();

        internal static char GetSeparatorFromFormatProvider(IFormatProvider provider)
        {
            var c = DefaultSeparatorChar;

            var formatInfo = NumberFormatInfo.GetInstance(provider);
            if (formatInfo.NumberDecimalSeparator.Length > 0 && c == formatInfo.NumberDecimalSeparator[0])
            {
                c = ';';
            }

            return c;
        }
    }
}
