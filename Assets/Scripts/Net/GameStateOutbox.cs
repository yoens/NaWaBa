using System;
using System.Collections.Generic;

// Sending side of the class policy (§3.3): reliable messages go out at once and in order;
// state messages wait until the next Tick and only the newest per (receiver, stream) is kept.
public sealed class GameStateOutbox
{
    private readonly Dictionary<string, (string to, string json)> pending =
        new Dictionary<string, (string, string)>();
    private readonly List<string> order = new List<string>();

    public void Put(string to, string stream, string json)
    {
        string key = to + "\n" + (stream ?? "");
        if (!pending.ContainsKey(key)) order.Add(key);
        pending[key] = (to, json);
    }

    // send(to, json): returns false when it could not go out now (it is then simply dropped:
    // a newer state follows).
    public void Flush(Func<string, string, bool> send)
    {
        foreach (string key in order)
            if (pending.TryGetValue(key, out var item)) send(item.to, item.json);
        pending.Clear();
        order.Clear();
    }

    public void Clear()
    {
        pending.Clear();
        order.Clear();
    }
}
