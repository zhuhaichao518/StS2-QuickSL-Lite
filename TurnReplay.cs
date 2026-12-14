// SPDX-License-Identifier: GPL-3.0-only
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Models;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;

namespace QuickSLLite;

// Record only manual commands. The game will regenerate hook actions and enemy turns.
internal sealed class TurnReplay : ICardSelector
{
    private static RunManager Runs => RunManager.Instance;
    private static CombatManager Combat => CombatManager.Instance;
    private static readonly List<INetAction> actions = new();
    private static readonly List<NetPlayerChoiceResult> choices = new();
    private static readonly List<Boundary> turns = new();
    private sealed record Boundary(int ActionCount, int ChoiceCount, byte[] State);
    private static CombatState? fight;
    private static bool unsupported;
    private static TurnReplay? playing;
    private readonly INetAction[] commands;
    private readonly NetPlayerChoiceResult[] selections;
    private readonly Boundary[] targets;
    private int selected;

    private static int lastTurn;
    private static void Mark(CombatState state)
    {
        if (fight != state || state.CurrentSide != CombatSide.Player || unsupported) return;
        if (state.Players.Count != 1 || state.Players[0].PlayerCombatState is not { } player) return;
        int number = player.TurnNumber;
        if (number == lastTurn) return;
        lastTurn = number;
        try
        {
            turns.Add(new Boundary(actions.Count, choices.Count, Snapshot(state)));
        }
        catch (Exception ex)
        {
            unsupported = true;
            GD.PrintErr("[QuickSLLite] Turn unavailable: " + ex.Message);
        }
    }

    public static void Init()
    {
        RunManager.Instance.RunStarted += state =>
        {
            Reset(null);
            if (!Reload.SinglePlayer()) return;
            Runs.ActionExecutor.BeforeActionExecuted += action =>
            {
                if (fight == null || playing != null || !Combat.IsInProgress ||
                    !ActionQueueSet.IsGameActionPlayerDriven(action)) return;
                try
                {
                    // A queued card can begin executing just before TurnStarted fires.
                    Mark(fight);
                    if (action is PlayCardAction or EndPlayerTurnAction or UsePotionAction or DiscardPotionGameAction)
                        actions.Add(action.ToNetAction());
                    else unsupported = true;
                }
                catch { unsupported = true; }
            };
            Runs.PlayerChoiceSynchronizer.PlayerChoiceReceived += (_, _, result) =>
            {
                if (fight != null && playing == null && Combat.IsInProgress) choices.Add(result);
            };
        };
        Combat.CombatSetUp += state => Reset(Reload.SinglePlayer() ? state : null);
        Combat.CombatEnded += _ => Reset(null);
        Combat.TurnStarted += Mark;
    }

    private static void Reset(CombatState? next)
    {
        fight = next;
        lastTurn = 0;
        unsupported = false;
        actions.Clear();
        choices.Clear();
        turns.Clear();
    }

    private static byte[] Snapshot(CombatState state)
    {
        var net = NetFullCombatState.FromRun(state.RunState, null);
        // Network sequence numbers can differ when loading a room from disk.
        net.nextChoiceIds.Clear();
        net.nextRewardIds.Clear();
        var writer = new PacketWriter { WarnOnGrow = false };
        net.Serialize(writer);
        writer.ZeroByteRemainder();
        return writer.Buffer[..writer.BytePosition];
    }

    private static bool Settled() => Combat.IsInProgress && !Combat.IsOverOrEnding &&
        !Combat.IsEnemyTurnStarted && !Combat.EndingPlayerTurnPhaseOne && !Combat.EndingPlayerTurnPhaseTwo &&
        !Combat.PlayerActionsDisabled && !Combat.IsStarting && !Combat.IsAboutToLose &&
        Runs.ActionQueueSet.IsEmpty && !Runs.ActionExecutor.IsRunning &&
        NPlayerHand.Instance is not { InCardPlay: true } and not { IsInCardSelection: true };

    public static bool Ready => !unsupported && fight != null && turns.Count > 0 &&
        Combat.DebugOnlyGetState() == fight && fight.CurrentSide == CombatSide.Player &&
        Runs.DebugOnlyGetState() is { CurrentRoom: CombatRoom { ParentEventId: null }, CurrentRoomCount: 1 } &&
        Settled();

    public static TurnReplay? Plan(SerializableRun save)
    {
        if (!Ready || save.PreFinishedRoom != null) return null;
        var state = Runs.DebugOnlyGetState()!;
        if (state.CurrentActIndex != save.CurrentActIndex ||
            !state.VisitedMapCoords.SequenceEqual(save.VisitedMapCoords)) return null;
        return new TurnReplay();
    }

    private TurnReplay()
    {
        targets = turns.ToArray();
        commands = actions.Take(targets[^1].ActionCount).ToArray();
        selections = choices.Take(targets[^1].ChoiceCount).ToArray();
    }

    public async Task Play(Func<Task> load)
    {
        var tree = (SceneTree)Engine.GetMainLoop();
        var speed = Engine.TimeScale;
        var disabled = tree.Root.GuiDisableInput;
        var overlay = new CanvasLayer { Layer = 100 };
        playing = this;
        try
        {
            tree.Root.AddChild(overlay);
            var status = new Label
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            overlay.AddChild(status);
            status.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
            status.Position = new Vector2(0, 105);
            status.AddThemeFontSizeOverride("font_size", 28);
            status.AddThemeConstantOverride("outline_size", 9);
            status.AddThemeColorOverride("font_outline_color", Colors.Black);
            status.AddThemeColorOverride("font_color", new Color(1, 0.86f, 0.52f));
            bool chinese = SaveManager.Instance.SettingsSave.Language is "zhs" or "zht";
            if (chinese)
                status.AddThemeFontOverride("font", new SystemFont { FontNames = ["Microsoft YaHei UI", "Microsoft JhengHei UI"] });
            string title = chinese ? "正在重放战斗" : "Replaying combat";
            status.Text = title;
            tree.Root.GuiDisableInput = true;
            using var selector = Runs.CardSelectorStack.UseLocalSelector(this);
            await load();
            Engine.TimeScale = Math.Max(speed, 3);
            int command = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                status.Text = $"{title}   {i + 1} / {targets.Length}";
                await Until(() => turns.Count > i && Settled(), tree);
                if (turns.Count != i + 1 || !turns[i].State.SequenceEqual(targets[i].State) ||
                    selected != targets[i].ChoiceCount)
                    throw new InvalidOperationException($"Turn {i + 1} did not match the recorded state");
                if (i + 1 == targets.Length) break;
                while (command < targets[i+1].ActionCount)
                {
                    var action = commands[command++].ToGameAction(Runs.DebugOnlyGetState()!.Players[0]);
                    Runs.ActionQueueSynchronizer.RequestEnqueue(action);
                    await Until(() => action.CompletionTask.IsCompleted, tree);
                    if (action.Exception != null) throw action.Exception;
                    if (action is not EndPlayerTurnAction && turns.Count == i + 1)
                        await Until(() => Settled() || turns.Count > i + 1, tree);
                }
            }
            // A second rewind must have the same prefix, including simulated selections.
            actions.Clear(); actions.AddRange(commands);
            choices.Clear(); choices.AddRange(selections);
            turns.Clear(); turns.AddRange(targets);
            GD.Print($"[QuickSLLite] Turn {targets.Length} verified");
        }
        finally
        {
            Engine.TimeScale = speed;
            tree.Root.GuiDisableInput = disabled;
            playing = null;
            if (GodotObject.IsInstanceValid(overlay)) overlay.QueueFree();
        }
    }

    private static async Task Until(Func<bool> done, SceneTree tree)
    {
        var start = Time.GetTicksMsec();
        while (!done())
        {
            if (unsupported || !Reload.SinglePlayer() || Time.GetTicksMsec() - start > 18000)
                throw new InvalidOperationException("Replay interrupted");
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
    }

    public Task<IEnumerable<CardModel>> GetSelectedCards(IEnumerable<CardModel> options, int minSelect, int maxSelect)
    {
        if (selected >= selections.Length) throw new InvalidOperationException("Unrecorded choice");
        var state = Runs.DebugOnlyGetState()!;
        var choice = PlayerChoiceResult.FromNetData(state.Players[0], state, selections[selected++]);
        var pool = options.ToList();
        var cards = choice.ChoiceType == PlayerChoiceType.Index
            ? choice.AsIndexes().Where(i => i >= 0).Select(i => pool[i]).ToList()
            : choice.AsCards(choice.ChoiceType).ToList();
        if (cards.Count < minSelect || cards.Count > maxSelect || cards.Any(c => !pool.Contains(c)))
            throw new InvalidOperationException("Choice mismatch");
        return Task.FromResult<IEnumerable<CardModel>>(cards);
    }

    public CardRewardSelection GetSelectedCardReward(IReadOnlyList<CardCreationResult> options,
        IReadOnlyList<CardRewardAlternative> alternatives) => throw new InvalidOperationException("Unsupported reward");
}
