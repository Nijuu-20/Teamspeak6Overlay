using System.Text.Json;
using static Teamspeak6Overlay.Core.Wire;

namespace Teamspeak6Overlay.Core;

/// <summary>Reduces Remote Apps events into current-channel data. Owned by one session.</summary>
public sealed class ChannelState
{
    private readonly Dictionary<ulong, Server> servers = [];
    private ulong? current;
    private ulong? pinned;
    public bool Authenticated { get; private set; }
    public bool CaptureMessages { get; set; } = true;

    public bool Apply(JsonElement message, DateTimeOffset now)
    {
        var p = message.Field("payload");
        var type = message.Str("type");
        if (type == "auth")
        {
            servers.Clear();
            current = p.Id("currentConnectionId");
            Authenticated = message.Field("status").Id("code") == 0;
            if (!Authenticated) return true;
            foreach (var c in p.Field("connections").Values())
            {
                if ((c.Id("id") ?? c.Id("connectionId")) is not ulong id || c.Id("status") == 0) continue;
                var s = servers[id] = new Server(id);
                s.Snapshot(c);
                s.Ready = (c.Id("status") ?? 4) >= 4;
            }
            return true;
        }
        if (!Authenticated) return false;

        if (type is "currentConnectionChanged" or "activeConnectionChanged" or "currentServerConnectionChanged")
        {
            current = p.Id("connectionId") ?? p.Id("currentConnectionId") ?? p.Id("newConnectionId");
            return true;
        }

        var source = p.Id("connectionId") ?? p.Id("serverConnectionHandlerId");
        if (source is null && servers.Count == 1) source = servers.Keys.First();
        if (source is not ulong connection) return false;
        if (type == "connectStatusChanged")
        {
            if (p.Id("status") is not ulong status) return false;
            if (status == 0)
            {
                if (connection == pinned) pinned = null;
                if (connection == current) current = null;
                return servers.Remove(connection);
            }
            if (status == 1) servers.Remove(connection);
            if (!servers.TryGetValue(connection, out var server)) servers[connection] = server = new(connection);
            server.Snapshot(p.Field("info"));
            server.Ready = status >= 4;
            if (status == 4 && !HasRoom(current)) current = connection;
            return true;
        }
        if (!servers.TryGetValue(connection, out var s1))
        {
            if (type is not ("clientMoved" or "channels" or "serverPropertiesUpdated")) return false;
            servers[connection] = s1 = new Server(connection);
        }

        return type switch
        {
            "talkStatusChanged" => s1.Talk(p),
            "clientMoved" or "clientMove" => s1.MoveClient(p, now),
            "clientPropertiesUpdated" or "clientUpdated" => s1.Properties(p),
            "clientSelfPropertyUpdated" => s1.SelfProperty(p),
            "serverPropertiesUpdated" => s1.ServerProperties(p.Field("properties")),
            "channels" => s1.Channels(p.Field("info")),
            "channelCreated" or "channelEdited" or "channelPropertiesUpdated" => s1.Channel(p),
            "textMessage" or "chatMessage" when CaptureMessages => s1.Text(p, now),
            _ => false
        };
    }

    private bool HasRoom(ulong? id) => id.HasValue && servers.TryGetValue(id.Value, out var s) && s.ChannelId != 0;

    public void Pin(ulong? id) => pinned = id;
    public void ClearMessages()
    {
        foreach (var s in servers.Values) s.Messages.Clear();
    }

    public Snapshot Read()
    {
        var rooms = servers.Values.Where(s => s.ChannelId != 0).Select(s => s.Room).ToArray();
        var id = HasRoom(pinned) ? pinned : HasRoom(current) ? current : rooms.FirstOrDefault()?.ConnectionId;
        if (id is not ulong active || !servers.TryGetValue(active, out var server)) return Snapshot.Empty;
        return new(server.Room, rooms, server.Members(), [.. server.Moves], [.. server.Messages]);
    }

    private sealed class User(ulong id)
    {
        public ulong Id => id;
        public ulong Channel;
        public string Name = "";
        public bool Talking, Microphone, Sound, Query;
        public string LabelText => Name.Length > 0 ? Name : L.T("User", Id);

        public void Update(JsonElement properties)
        {
            var name = Label(properties.Str("nickname"));
            if (name.Length > 0) Name = name;
            if (properties.Id("type") is ulong kind) Query = kind == 1;
            Talking = properties.Field("flagTalking").Talking() ?? Talking;
            Microphone = properties.Field("inputMuted").AsFlag() ?? Microphone;
            Sound = properties.Field("outputMuted").AsFlag() ?? Sound;
        }
    }

    private sealed class Server(ulong id)
    {
        public bool Ready;
        private readonly Dictionary<ulong, User> users = [];
        private readonly Dictionary<ulong, string> channels = [];
        private ulong self;
        private string name = "";
        public readonly List<Move> Moves = [];
        public readonly List<ChatLine> Messages = [];
        public ulong ChannelId => self != 0 && users.TryGetValue(self, out var me) ? me.Channel : 0;

        private IEnumerable<User> Here
        {
            get
            {
                var cid = ChannelId;
                return users.Values.Where(u => !u.Query && u.Channel == cid && cid != 0);
            }
        }
        public Room Room => new(id, ChannelId, name.Length > 0 ? name : L.T("Server", id),
            channels.GetValueOrDefault(ChannelId) ?? L.T("Channel", ChannelId), Here.Count());

        public Member[] Members() => Here
            .OrderBy(u => u.Id != self).ThenBy(u => u.LabelText, StringComparer.OrdinalIgnoreCase).ThenBy(u => u.Id)
            .Select(u => new Member(u.Id, u.LabelText, u.Talking, u.Microphone, u.Sound, u.Id == self)).ToArray();

        public void Snapshot(JsonElement info)
        {
            if (info.Id("clientId") is > 0 and ulong me) self = me;
            if (Label(info.Str("serverName")) is { Length: > 0 } title) name = title;
            ServerProperties(info.Field("properties"));
            Channels(info.Field("channelInfos"));
            foreach (var item in info.Field("clientInfos").Values())
            {
                if ((item.Id("id") ?? item.Id("clientId")) is not ulong uid) continue;
                var user = users[uid] = new(uid) { Channel = item.Id("channelId") ?? 0 };
                user.Update(item.Field("properties"));
                user.Talking = item.Field("talkStatus").Talking() ?? user.Talking;
            }
        }

        public bool ServerProperties(JsonElement properties)
        {
            var value = Label(properties.Str("name"));
            if (value.Length == 0) return false;
            name = value;
            return true;
        }

        public bool Channels(JsonElement info)
        {
            foreach (var item in info.Field("rootChannels").Values()) Channel(item);
            foreach (var items in info.Field("subChannels").Values())
                foreach (var item in items.Values()) Channel(item);
            return true;
        }

        public bool Channel(JsonElement p)
        {
            if ((p.Id("channelId") ?? p.Id("id")) is not ulong cid) return false;
            var value = Label(p.Field("properties").Str("name"));
            if (value.Length == 0) return false;
            channels[cid] = value;
            return ChannelId == cid;
        }

        public bool Properties(JsonElement p)
        {
            if (p.Id("clientId") is not ulong uid || !users.TryGetValue(uid, out var user)) return false;
            user.Update(p.Field("properties"));
            return user.Channel == ChannelId;
        }

        public bool SelfProperty(JsonElement p)
        {
            if (!users.TryGetValue(self, out var user)) return false;
            var value = p.Field("newValue");
            switch (p.Str("flag"))
            {
                case "inputMuted":
                    user.Microphone = value.AsFlag() ?? user.Microphone;
                    if (user.Microphone) user.Talking = false;
                    break;
                case "outputMuted": user.Sound = value.AsFlag() ?? user.Sound; break;
                case "nickname": user.Name = Label(p.Str("newValue")); break;
                case "flagTalking": user.Talking = value.Talking() ?? user.Talking; break;
                default: return false;
            }
            return true;
        }

        public bool Talk(JsonElement p)
        {
            if (p.Id("clientId") is not ulong uid || !users.TryGetValue(uid, out var user)) return false;
            if (p.Field("isWhisper").AsFlag() == true) return false;
            if (p.Field("status").Talking() is not bool talking || talking == user.Talking) return false;
            user.Talking = talking;
            return user.Channel == ChannelId;
        }

        public bool MoveClient(JsonElement p, DateTimeOffset now)
        {
            if (p.Id("clientId") is not ulong uid || p.Id("newChannelId") is not ulong next) return false;
            var here = ChannelId;
            var known = users.TryGetValue(uid, out var user);
            user ??= new(uid);
            var old = known ? user.Channel : p.Id("oldChannelId") ?? 0;
            var gone = next == 0 || p.Id("visibility") == 2 && uid != self;
            if (gone) next = 0;
            if (old != next) user.Talking = false;
            user.Update(p.Field("properties"));
            user.Channel = next;
            if (gone) users.Remove(uid);
            else users[uid] = user;

            if (uid == self && old != next)
            {
                Moves.Clear();
                Messages.Clear();
            }
            else if (uid != self && Ready && here != 0 && !user.Query && old != next &&
                     (next == here || known && old == here))
            {
                Moves.Add(new(user.LabelText, next == here, now));
                if (Moves.Count > 3) Moves.RemoveAt(0);
            }
            return uid == self || next == here || old == here;
        }

        public bool Text(JsonElement p, DateTimeOffset now)
        {
            // Never infer a channel message just because its sender happens to share our channel.
            var mode = p.Str("targetMode");
            if (ChannelId == 0 || !(p.Id("targetMode") == 2 ||
                string.Equals(mode, "channel", StringComparison.OrdinalIgnoreCase))) return false;
            var channel = p.Id("channelId") ?? p.Id("targetChannelId");
            if (channel is > 0 && channel != ChannelId) return false;

            var invoker = p.Field("invoker");
            var from = invoker.Id("id") ?? invoker.Id("clientId") ?? p.Id("fromId") ?? p.Id("invokerId")
                ?? p.Field("from").Id("id") ?? p.Id("clientId") ?? p.Id("from");
            User? sender = from is ulong uid ? users.GetValueOrDefault(uid) : null;
            if (sender != null && sender.Channel != ChannelId) return false;
            var nick = new[] { invoker.Str("name"), invoker.Str("nickname"), p.Str("fromName"),
                p.Str("invokerName"), p.Field("sender").Str("name"), p.Field("from").Str("name"), sender?.Name, p.Str("from") }
                .Select(n => Label(n)).FirstOrDefault(n => n.Length > 0);
            var body = PlainMessage(p.Str("message") is { Length: > 0 } text ? text : p.Str("text"));
            if (body.Length == 0) return false;
            Messages.Add(new(nick ?? L.T("Member"), body, now));
            if (Messages.Count > 100) Messages.RemoveAt(0);
            return true;
        }
    }
}
