// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using Godot;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Runs;

namespace QuickSLLite;

// A small, per-profile timeline. Only complete saves confirmed by the game are added.
internal static class Checkpoints
{
    private sealed record Entry(string Json, string Key);
    private static readonly List<Entry> items = new();
    private static int position = -1;
    private static string file = "";
    private static ModStorage Store => ModStorage.For("QuickSLLite");
    private static string PathForProfile => $"history-{SaveManager.Instance.CurrentProfileId}.txt";

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static Entry Make(SerializableRun save)
    {
        string json = JsonSerializationUtility.ToJson(save);
        var normalized = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        // Continuing a run writes it again with a new clock and reload count.
        foreach (string field in new[] { "save_time", "run_time", "num_reloads", "map_drawings" })
            normalized.Remove(field);
        return new Entry(json, Hash(normalized.ToJsonString()));
    }

    private static SerializableRun Parse(string json)
    {
        var result = JsonSerializationUtility.FromJson<SerializableRun>(json);
        if (!result.Success || result.SaveData == null) throw new InvalidOperationException("Invalid checkpoint");
        return result.SaveData;
    }

    private static bool SameRun(SerializableRun a, SerializableRun b) =>
        a.Players.Count == 1 && b.Players.Count == 1 && a.StartTime == b.StartTime &&
        a.SchemaVersion == b.SchemaVersion && a.GameMode == b.GameMode &&
        a.Players[0].CharacterId == b.Players[0].CharacterId &&
        a.SerializableRng.Seed == b.SerializableRng.Seed;

    private static void ReadHistory()
    {
        items.Clear();
        position = -1;
        file = PathForProfile;
        if (!Store.Exists(file)) return;
        try
        {
            string[] lines = (Store.ReadText(file) ?? string.Empty).Split('\n');
            if (lines.Length is < 2 or > 7) throw new FormatException();
            int index = int.Parse(lines[0]);
            if (index < 0 || index >= lines.Length - 1) throw new FormatException();
            foreach (var line in lines.Skip(1))
            {
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(line[64..]));
                if (line[..64] != Hash(json)) throw new FormatException();
                items.Add(Make(Parse(json)));
            }
            position = index;
        }
        catch (Exception ex)
        {
            items.Clear();
            GD.PrintErr("[QuickSLLite] Old history ignored: " + ex.Message);
        }
    }

    private static void Persist()
    {
        var body = string.Join("\n", items.Select(x => Hash(x.Json) +
            Convert.ToBase64String(Encoding.UTF8.GetBytes(x.Json))));
        Store.WriteText(file, position + "\n" + body);
    }

    public static void Track(RunState state)
    {
        var manager = SaveManager.Instance;
        manager.Saved -= Capture;
        if (!Reload.SinglePlayer()) return;
        manager.Saved += Capture;
        Capture();
    }

    private static void Capture()
    {
        try
        {
            var manager = SaveManager.Instance;
            if (!Reload.SinglePlayer() || !manager.HasRunSave) return;
            var read = manager.LoadRunSave();
            if (!read.Success || read.SaveData is not { } save || save.Players.Count != 1 ||
                save.SerializableRng.Seed != RunManager.Instance.DebugOnlyGetState()?.Rng.StringSeed) return;
            Remember(save);
        }
        catch (Exception ex) { GD.PrintErr("[QuickSLLite] History unavailable: " + ex.Message); }
    }

    private static void Remember(SerializableRun save)
    {
        if (file != PathForProfile) ReadHistory();
        var entry = Make(save);
        if (position >= 0 && !SameRun(Parse(items[position].Json), save))
        {
            items.Clear();
            position = -1;
        }
        if (position >= 0 && items[position].Key == entry.Key) return;

        // Loading an existing checkpoint moves the cursor without losing the newer save.
        int match = items.FindIndex(x => x.Key == entry.Key);
        if (match >= 0) position = match;
        else
        {
            items.RemoveRange(position + 1, items.Count - position - 1);
            items.Add(entry);
            if (items.Count > 6) items.RemoveAt(0);
            position = items.Count - 1;
        }
        Persist();
        GD.Print($"[QuickSLLite] Checkpoint {position+1}/{items.Count}");
    }

    public static bool CanMove(int offset) =>
        position >= 0 && position + offset >= 0 && position + offset < items.Count &&
        file == PathForProfile;

    public static SerializableRun? Find(SerializableRun current, int offset)
    {
        Remember(current);
        if (!CanMove(offset)) return null;
        var target = Parse(items[position + offset].Json);
        if (!SameRun(target, current)) return null;
        target.NumReloads = current.NumReloads;
        return target;
    }
}
