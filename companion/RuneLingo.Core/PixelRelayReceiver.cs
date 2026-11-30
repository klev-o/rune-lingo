namespace RuneLingo.Core;

public sealed class PixelRelayReceiver(TimeProvider? timeProvider = null)
{
    private const int PendingLimit = 32;
    private const int SeenLimit = 256;
    private static readonly TimeSpan Expiration = TimeSpan.FromSeconds(15);
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly Dictionary<(uint Session, uint Sequence), PendingMessage> pending = [];
    private readonly HashSet<(uint Session, uint Sequence)> seen = [];
    private readonly Queue<(uint Session, uint Sequence)> seenOrder = [];

    public int RejectedFrames { get; private set; }
    public int IncompleteMessages { get; private set; }

    public void ExpireIncomplete()
    {
        if (pending.Count == 0)
            return;
        var time = clock.GetTimestamp();
        foreach (var entry in pending.Where(entry => clock.GetElapsedTime(entry.Value.StartTime, time) >= Expiration).ToArray())
        {
            pending.Remove(entry.Key);
            IncompleteMessages++;
        }
    }

    public RelayFrameState ReadFrame(ReadOnlySpan<byte> frame, out ChatMessage? message) => ReadFrame(frame, out message, out _);

    public RelayFrameState ReadFrame(ReadOnlySpan<byte> frame, out ChatMessage? message, out RelayOverlayAnchor? overlay) =>
        ReadFrame(frame, out message, out overlay, out _);

    public RelayFrameState ReadFrame(ReadOnlySpan<byte> frame, out ChatMessage? message, out RelayOverlayAnchor? overlay, out RelayDraft? draft)
    {
        ExpireIncomplete();
        message = null;
        draft = null;
        var state = PixelRelayProtocol.Decode(frame, out var fragment, out overlay);
        if (state == RelayFrameState.Corrupt)
            RejectedFrames++;
        if (fragment.Payload is null)
            return state;

        var key = (fragment.Session, fragment.Sequence);
        if (seen.Contains(key))
            return state;

        if (!pending.TryGetValue(key, out var current))
        {
            if (pending.Count >= PendingLimit)
            {
                pending.Remove(pending.MinBy(entry => entry.Value.StartTime).Key);
                IncompleteMessages++;
            }
            current = new PendingMessage(fragment.Count, fragment.Kind, clock.GetTimestamp());
            pending.Add(key, current);
        }
        if (current.Parts.Length != fragment.Count || current.Kind != fragment.Kind)
        {
            pending.Remove(key);
            Remember(key);
            RejectedFrames++;
            return RelayFrameState.Corrupt;
        }
        if (current.Parts[fragment.Index] is { } old)
        {
            if (old.AsSpan().SequenceEqual(fragment.Payload))
                return state;
            pending.Remove(key);
            Remember(key);
            RejectedFrames++;
            return RelayFrameState.Corrupt;
        }
        current.Parts[fragment.Index] = fragment.Payload;
        if (++current.Received != fragment.Count)
            return state;

        pending.Remove(key);
        Remember(key);
        var payload = new byte[current.Parts.Sum(part => part!.Length)];
        var position = 0;
        foreach (var part in current.Parts)
        {
            part!.CopyTo(payload, position);
            position += part.Length;
        }
        if (current.Kind == 4)
            draft = PixelRelayProtocol.DecodeDraft(payload);
        else
            message = PixelRelayProtocol.DecodeMessage(payload, current.Kind);
        if (message is not null || draft is not null)
            return state;
        RejectedFrames++;
        return RelayFrameState.Corrupt;
    }

    private void Remember((uint Session, uint Sequence) key)
    {
        seen.Add(key);
        seenOrder.Enqueue(key);
        if (seenOrder.Count > SeenLimit)
            seen.Remove(seenOrder.Dequeue());
    }

    private sealed class PendingMessage(int count, byte kind, long startTime)
    {
        public byte[]?[] Parts { get; } = new byte[count][];
        public byte Kind { get; } = kind;
        public long StartTime { get; } = startTime;
        public int Received { get; set; }
    }
}
