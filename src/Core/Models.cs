namespace Teamspeak6Overlay.Core;

public record Member(ulong Id, string Name, bool Talking, bool MicrophoneMuted = false,
    bool SoundMuted = false, bool IsSelf = false);

public record Move(string Name, bool Joined, DateTimeOffset Time);
public record ChatLine(string Name, string Text, DateTimeOffset Time);
public record Room(ulong ConnectionId, ulong ChannelId, string Server, string Channel, int Count);
public record Snapshot(Room? Current, Room[] Rooms, Member[] Members, Move[] Moves, ChatLine[] Messages)
{
    public static readonly Snapshot Empty = new(null, [], [], [], []);
}

public record Display(Member[] Members, Move[] Moves, ChatLine[] Messages)
{
    public static Display Select(Snapshot state, Options options, DateTimeOffset now, bool history)
    {
        if (!options.Visible) return new([], [], []);
        var members = options.Mode == VoiceMode.Everyone
            ? state.Members : state.Members.Where(m => m.Talking).ToArray();
        var moves = options.ShowMoves
            ? state.Moves.Where(m => now - m.Time < TimeSpan.FromSeconds(5)).TakeLast(3).ToArray() : [];
        var lines = options.ShowChat
            ? history ? state.Messages.TakeLast(8).ToArray()
                : state.Messages.Where(m => now - m.Time < TimeSpan.FromSeconds(options.ChatSeconds)).TakeLast(4).ToArray()
            : [];
        return new(members, moves, lines);
    }
}
