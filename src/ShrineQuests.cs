using System;
using System.Collections.Generic;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace QuestTracker;

/// <summary>
/// Charge shrine quests (Chaos Tome, Sucky Magnet): counts the shrines on the current stage and, for Chaos Tome,
/// fails the run when the player leaves a zone while it charges or moves on with shrines left. Only reads game data.
/// </summary>
internal static class ShrineQuests
{
    private const string ChaosTome = "a_chaosTome", SuckyMagnet = "a_suckyMagnet";

    public static bool Applies(string id) => Is(id, ChaosTome) || Is(id, SuckyMagnet);
    private static bool NoLeave(string id) => Is(id, ChaosTome);
    private static bool Active(TrackedQuest q)
    {
        if (!Applies(q.Id) || q.Ach == null || q.WasCompleteWhenPinned) return false;
        try { return !q.Ach.IsCompleted(); } catch { return false; }
    }
    private static bool Is(string id, string name) => string.Equals(id, name, StringComparison.OrdinalIgnoreCase);

    public static int Total { get; private set; }
    public static int Charged { get; private set; }
    public static string RunFail { get; private set; } // why the no-leave run is ruined, or null

    private static int _endTotal, _endCharged; // the stage as last seen while its own shrines were loaded
    private static readonly HashSet<IntPtr> Charging = new();
    private static int _gapAtStart = -1; // game's "charged" minus "charged without leaving" when the run started

    public static void OnRunStarted()
    {
        RunFail = null;
        _gapAtStart = -1;
        ResetStage();
    }

    /// <summary>Called when a new stage begins; <paramref name="finished"/> is the stage that just ended (1-based, 0 = none).</summary>
    public static void OnStageStarted(int finished)
    {
        int left = _endTotal - _endCharged;
        if (finished > 0 && left > 0)
            Fail(L.T($"FAILED: {left} shrines left on stage {finished}", $"فشلت: بقي {left} مزارات في المرحلة {finished}"));
        ResetStage();
    }

    private static void ResetStage()
    {
        Total = Charged = _endTotal = _endCharged = 0;
        Charging.Clear();
    }

    public static void Tick(List<TrackedQuest> pinned)
    {
        if (!pinned.Exists(Active)) { ResetStage(); return; }

        int total = 0, charged = 0;
        foreach (var o in Object.FindObjectsOfType(Il2CppType.Of<ChargeShrine>()))
        {
            var s = o.TryCast<ChargeShrine>();
            if (s == null) continue;
            total++;
            bool done = s.completed || s.rewardGiven;
            if (done) charged++;
            if (s.charging) Charging.Add(s.Pointer);
            else if (Charging.Remove(s.Pointer) && !done) Fail(L.T("FAILED: you left the charge zone", "فشلت: خرجت من منطقة الشحن"));
        }
        Total = total;
        Charged = charged;
        // Charged shrines only vanish when the stage unloads, so a drop means the next stage is loading: keep the old snapshot.
        if (charged >= _endCharged) { _endTotal = total; _endCharged = charged; }

        // The game's own record: every shrine charged with a step outside the zone widens this gap.
        try
        {
            int gap = AchievementTracker.chargedShrines - AchievementTracker.chargedShrinesNoInterruptions;
            if (_gapAtStart < 0 || gap < _gapAtStart) _gapAtStart = gap;
            else if (gap > _gapAtStart) Fail(L.T("FAILED: you left the charge zone", "فشلت: خرجت من منطقة الشحن"));
        }
        catch { }
    }

    private static void Fail(string why)
    {
        if (RunFail != null) return;
        RunFail = why;
        foreach (var q in Tracker.Pinned)
            if (NoLeave(q.Id) && Active(q)) Hud.Toast($"{q.Title}: {why}", Hud.RedColor, 5f);
    }

    /// <summary>Title row: "7/15" with a bar. Status line: what's left, kept short so it fits on one line.</summary>
    public static void Update(TrackedQuest q)
    {
        if (Total > 0)
        {
            q.Badge = $"{Charged}/{Total}";
            q.Progress = Charged / (float)Total;
        }

        if (NoLeave(q.Id) && RunFail != null)
        {
            q.Status = QuestStatus.Failed;
            q.StatusText = RunFail;
            return;
        }

        q.Status = QuestStatus.InProgress;
        if (Total == 0) { q.StatusText = L.T("Looking for charge shrines...", "جار البحث عن مزارات الشحن..."); return; }

        int left = Total - Charged;
        string stage = NoLeave(q.Id) ? L.T($"Stage {Tracker.StageIndex}/3  ·  ", $"المرحلة {Tracker.StageIndex}/3  ·  ") : "";
        string rest = left > 0
            ? L.T($"{left} shrines left", $"متبقي {left} مزارات")
            : L.T("All charged!", "كلها مشحونة!");
        q.StatusText = stage + rest;
    }
}
