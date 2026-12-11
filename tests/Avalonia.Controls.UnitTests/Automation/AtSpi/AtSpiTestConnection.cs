using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Avalonia.Automation.Peers;
using Avalonia.DBus;
using Avalonia.FreeDesktop.AtSpi;
using Xunit;

namespace Avalonia.Controls.UnitTests.Automation.AtSpi;

/// <summary>
/// An AT-SPI server over a connection that goes nowhere and records the events sent to it.
/// </summary>
internal sealed class AtSpiTestConnection : IAsyncDisposable
{
    private const string FlushInterface = "test.Flush";
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

    private readonly RecordingWire _wire = new();
    private readonly DBusConnection _connection;

    public AtSpiTestConnection()
    {
        _connection = new DBusConnection(_wire);
        Server = new AtSpiServer(_connection);
    }

    public AtSpiServer Server { get; }

    public AtSpiNode ReadTree(AutomationPeer rootPeer)
    {
        var root = Server.GetOrCreateNode(rootPeer);
        Assert.True(Server.AttachNode(root, parent: null));
        ReadChildren(root);
        return root;
    }

    public void ReadChildren(AtSpiNode node)
    {
        foreach (var child in node.EnsureChildren())
            ReadChildren(child);
    }

    public AtSpiNode GetNode(Control control)
    {
        var node = Server.TryGetAttachedNode(ControlAutomationPeer.CreatePeerForElement(control));
        Assert.NotNull(node);
        return node;
    }

    /// <summary>
    /// Returns the events sent since the last call, in the order they were sent.
    /// </summary>
    public AtSpiTestEvent[] TakeEvents()
    {
        // Once this message is out, so is every event before it.
        var flush = DBusMessage.CreateSignal((DBusObjectPath)"/test", FlushInterface, "Flush");
        Assert.True(_connection.SendMessageAsync(flush).Wait(s_timeout), "The connection did not send its messages.");

        return _wire.TakeSent()
            .Where(x => x.Interface != FlushInterface)
            .Select(x => new AtSpiTestEvent(
                x.Path?.ToString() ?? string.Empty,
                x.Member ?? string.Empty,
                x.Body.Count > 0 ? x.Body[0] as string ?? string.Empty : string.Empty,
                x.Body.Count > 1 && x.Body[1] is int detail ? detail : 0))
            .ToArray();
    }

    public ValueTask DisposeAsync()
        => Server.DisposeAsync();

    private sealed class RecordingWire : IDBusWireConnection
    {
        private readonly Channel<DBusMessage> _received = Channel.CreateUnbounded<DBusMessage>();
        private readonly List<DBusMessage> _sent = [];

        public bool IsPeerToPeer => true;
        public ChannelReader<DBusMessage> ReceivingReader => _received.Reader;

        public List<DBusMessage> TakeSent()
        {
            lock (_sent)
            {
                var result = _sent.ToList();
                _sent.Clear();
                return result;
            }
        }

        public Task SendAsync(DBusMessage message, CancellationToken cancellationToken = default)
        {
            lock (_sent)
                _sent.Add(message);
            return Task.CompletedTask;
        }

        public Task<DBusMessage> SendWithReplyAsync(DBusMessage message, CancellationToken cancellationToken = default)
            => Task.FromException<DBusMessage>(new NotSupportedException("Nothing answers on a test connection."));

        public Task<string?> GetUniqueNameAsync()
            => Task.FromResult<string?>(":test");

        public ValueTask DisposeAsync()
        {
            _received.Writer.TryComplete();
            return default;
        }
    }
}
