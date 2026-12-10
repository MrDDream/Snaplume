using System.Collections.Concurrent;
using Snaplume.Core;
using Snaplume.Platform.Linux.DBus;
using Snaplume.Platform.Linux.Util;
using Tmds.DBus.Protocol;

namespace Snaplume.Platform.Linux.Shell;

/// <summary>
/// Desktop notifications (org.freedesktop.Notifications). A click on the notification invokes its "default"
/// action, reported by the ActionInvoked signal.
/// </summary>
internal sealed class Notifications : IDisposable
{
    public enum Urgency : byte { Low = 0, Normal = 1, Critical = 2 }

    private const string Service = "org.freedesktop.Notifications";
    private const string ObjectPath = "/org/freedesktop/Notifications";

    /// <summary>The actions of each notification shown, by key ("default" for a click on its body).</summary>
    private readonly ConcurrentDictionary<uint, Dictionary<string, Action>> _clicks = new();
    private Task<IReadOnlySet<string>?>? _capabilities;
    private readonly SemaphoreSlim _watchGate = new(1, 1);
    private IDisposable? _actionWatch;
    private IDisposable? _closedWatch;
    private volatile bool _disposed;

    public async Task ShowAsync(string title, string text, Urgency urgency, Action? onClick)
    {
        try
        {
            var connection = await DBusCalls.SessionAsync().ConfigureAwait(false);
            await EnsureWatchesAsync(connection).ConfigureAwait(false);
            bool markup = (await CapabilitiesAsync().ConfigureAwait(false)).Contains("body-markup");
            var hints = new Dictionary<string, VariantValue>
            {
                ["urgency"] = VariantValue.Byte((byte)urgency),
                ["desktop-entry"] = VariantValue.String(Xdg.AppId),
            };
            var actions = onClick != null ? new[] { "default", Loc.T("Linux.NotificationOpen") } : Array.Empty<string>();
            var id = await DBusCalls.CallAsync(connection, (m, _) => m.GetBodyReader().ReadUInt32(), Service, ObjectPath, Service, "Notify",
                new DString("Snaplume"), new DUInt(0), new DString(Xdg.AppId), new DString(title), new DString(BodyFor(text, markup)),
                new DStrings(actions), new DOptions(hints), new DInt(urgency == Urgency.Critical ? 0 : -1)).ConfigureAwait(false);
            if (onClick != null) _clicks[id] = new Dictionary<string, Action> { ["default"] = onClick };
        }
        catch (Exception ex)
        {
            ErrorLog.Write($"Notification « {title} »", ex);
        }
    }

    /// <summary>A notification with buttons; false when the server shows no buttons ("actions" capability) or fails.</summary>
    public async Task<bool> ShowActionsAsync(string title, string text, IReadOnlyList<NotificationAction> buttons, Action? onClick)
    {
        try
        {
            var capabilities = await CapabilitiesAsync().ConfigureAwait(false);
            if (!capabilities.Contains("actions")) return false;
            bool markup = capabilities.Contains("body-markup");
            var connection = await DBusCalls.SessionAsync().ConfigureAwait(false);
            await EnsureWatchesAsync(connection).ConfigureAwait(false);
            var hints = new Dictionary<string, VariantValue>
            {
                ["urgency"] = VariantValue.Byte((byte)Urgency.Normal),
                ["desktop-entry"] = VariantValue.String(Xdg.AppId),
            };
            var keys = new Dictionary<string, Action>();
            var actions = new List<string>();
            if (onClick != null)
            {
                keys["default"] = onClick;
                actions.AddRange(["default", Loc.T("Linux.NotificationOpen")]);
            }
            for (int i = 0; i < buttons.Count; i++)
            {
                keys["action" + i] = buttons[i].Run;
                actions.AddRange(["action" + i, buttons[i].Label]);
            }
            var id = await DBusCalls.CallAsync(connection, (m, _) => m.GetBodyReader().ReadUInt32(), Service, ObjectPath, Service, "Notify",
                new DString("Snaplume"), new DUInt(0), new DString(Xdg.AppId), new DString(title), new DString(BodyFor(text, markup)),
                new DStrings(actions.ToArray()), new DOptions(hints), new DInt(-1)).ConfigureAwait(false);
            _clicks[id] = keys;
            return true;
        }
        catch (Exception ex)
        {
            ErrorLog.Write($"Notification « {title} »", ex);
            return false;
        }
    }

    /// <summary>Taken when the server could not be asked: no buttons, text escaped (most servers read markup).</summary>
    private static readonly IReadOnlySet<string> Unknown = new HashSet<string>(StringComparer.Ordinal) { "body-markup" };

    /// <summary>
    /// What the notification server supports ("actions", "body-markup"…): asked once it has answered, asked again after a
    /// failure (the server may not be up yet at login).
    /// </summary>
    private async Task<IReadOnlySet<string>> CapabilitiesAsync()
    {
        var asking = _capabilities ??= ReadCapabilitiesAsync();
        if (await asking.ConfigureAwait(false) is { } capabilities) return capabilities;
        _ = Interlocked.CompareExchange(ref _capabilities, null, asking);
        return Unknown;
    }

    private static async Task<IReadOnlySet<string>?> ReadCapabilitiesAsync()
    {
        try
        {
            var connection = await DBusCalls.SessionAsync().ConfigureAwait(false);
            var capabilities = await DBusCalls.CallAsync(connection, (m, _) => m.GetBodyReader().ReadArrayOfString(), Service, ObjectPath, Service,
                "GetCapabilities").ConfigureAwait(false);
            return new HashSet<string>(capabilities, StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Capacités des notifications", ex);
            return null;
        }
    }

    /// <summary>The text of a notification: escaped only for a server that reads markup (others show it as typed).</summary>
    internal static string BodyFor(string text, bool markup) => markup ? EscapeBody(text) : text;

    /// <summary>Servers that support body markup interpret &amp;, &lt; and &gt;: file names must not become tags.</summary>
    internal static string EscapeBody(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    /// <summary>Subscribes once, however many notifications are shown at the same time.</summary>
    private async Task EnsureWatchesAsync(DBusConnection connection)
    {
        if (_closedWatch != null) return;
        await _watchGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_closedWatch != null || _disposed) return;
            _actionWatch = await DBusCalls.WatchAsync(connection, Service, ObjectPath, Service, "ActionInvoked",
                (message, _) =>
                {
                    var reader = message.GetBodyReader();
                    return (Id: reader.ReadUInt32(), Action: reader.ReadString());
                },
                invoked =>
                {
                    if (_clicks.TryRemove(invoked.Id, out var keys) && keys.TryGetValue(invoked.Action, out var action))
                        UiActions.Post(action, "Clic sur une notification");
                }).ConfigureAwait(false);
            _closedWatch = await DBusCalls.WatchAsync(connection, Service, ObjectPath, Service, "NotificationClosed",
                (message, _) => message.GetBodyReader().ReadUInt32(),
                // Some servers send ActionInvoked after NotificationClosed: the action is forgotten a little later.
                id => _ = Task.Delay(2000).ContinueWith(_ => _clicks.TryRemove(id, out Dictionary<string, Action>? _), TaskScheduler.Default)).ConfigureAwait(false);
            if (_disposed) DisposeWatches();
        }
        finally
        {
            _watchGate.Release();
        }
    }

    private void DisposeWatches()
    {
        _actionWatch?.Dispose();
        _closedWatch?.Dispose();
    }

    public void Dispose()
    {
        // Watches still being created are disposed by EnsureWatchesAsync.
        _disposed = true;
        DisposeWatches();
    }
}
