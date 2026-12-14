// SPDX-License-Identifier: GPL-3.0-only
// Adapted from Erasels' Quick Restart 2. See README.md for provenance and changes.
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace QuickSLLite;

[ModInitializer(nameof(Initialize))]
public static class Reload
{
    private enum Mode { Latest, Turn, Previous, Next }
    private static Mode held;
    private static ulong HoldMs => held switch { Mode.Latest => 2000, Mode.Turn => 800, _ => 1500 };
    private static bool busy, wasDown;
    private static ulong? pressedAt;
    private static ProgressBar? meter;

    public static void Initialize()
    {
        RunManager.Instance.RunStarted += Checkpoints.Track;
        TurnReplay.Init();
        var tree = (SceneTree)Engine.GetMainLoop();
        tree.NodeAdded += node =>
        {
            if (node is NPauseMenu menu)
                menu.Ready += () => AddButton(menu);
        };
        tree.Root.FocusExited += CancelHold;
        tree.ProcessFrame += CheckKey;
        GD.Print("[QuickSLLite] Ready");
    }

    internal static bool SinglePlayer() =>
        RunManager.Instance is { IsInProgress: true, ShouldSave: true,
            NetService.Type: NetGameType.Singleplayer };

    private static bool Available() =>
        !busy && SinglePlayer() &&
        RunManager.Instance is { IsGameOver: false, IsAbandoned: false,
            HasRunEnded: false, IsCleaningUp: false, IsChangingRooms: false } &&
        NGame.Instance?.CurrentRunNode is not null &&
        !NGame.Instance.Transition.InTransition &&
        SaveManager.Instance is { CurrentRunSaveTask: null, HasRunSave: true };

    private static void CancelHold()
    {
        pressedAt = null;
        if (GodotObject.IsInstanceValid(meter)) meter!.Hide();
    }

    private static void CheckKey()
    {
        Mode? mode = Input.IsKeyPressed(Key.R) ? Mode.Latest :
            Input.IsKeyPressed(Key.F4) ? Mode.Turn :
            Input.IsKeyPressed(Key.F8) ? Mode.Previous :
            Input.IsKeyPressed(Key.F9) ? Mode.Next : null;
        bool down = mode.HasValue;
        bool fresh = down && !wasDown;
        wasDown = down;
        if (!fresh && pressedAt == null) return;
        if (!down || Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Alt) ||
            Input.IsKeyPressed(Key.Meta) || Input.IsKeyPressed(Key.Shift) ||
            NGame.Instance?.GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit ||
            (!fresh && mode != held) || (fresh && !Allowed(mode!.Value)))
        {
            CancelHold();
            return;
        }
        ulong now = Time.GetTicksMsec();
        if (fresh)
        {
            held = mode!.Value; pressedAt = now;
            if (!GodotObject.IsInstanceValid(meter))
            {
                meter = new ProgressBar
                {
                    Name = "QuickSLHold", Size = new Vector2(112, 10), ZIndex = 1000,
                    ShowPercentage = false, MaxValue = HoldMs, MouseFilter = Control.MouseFilterEnum.Ignore
                };
                NGame.Instance!.AddChild(meter);
            }
            meter!.MaxValue = HoldMs; meter.Show();
        }
        if (!GodotObject.IsInstanceValid(meter) || !SinglePlayer() ||
            RunManager.Instance.IsChangingRooms || busy)
        {
            CancelHold();
            return;
        }
        ulong elapsed = now - pressedAt!.Value;
        var viewport = meter!.GetViewport();
        meter.GlobalPosition = (viewport.GetMousePosition() + new Vector2(18, 22))
            .Clamp(Vector2.Zero, viewport.GetVisibleRect().Size - meter.Size);
        meter.Value = elapsed;
        if (elapsed >= HoldMs)
        {
            CancelHold();
            Request(held);
        }
    }

    private static void AddButton(NPauseMenu menu)
    {
        if (!SinglePlayer()) return;
        Add(menu, Mode.Latest, "QuickSLReload", "快速读档", "快速讀檔", "Quick Reload");
        if (TurnReplay.Ready)
            Add(menu, Mode.Turn, "QuickSLTurn", "重打本回合", "重打本回合", "Restart Turn");
        if (Checkpoints.CanMove(-1))
            Add(menu, Mode.Previous, "QuickSLPrevious", "上一存档", "上一存檔", "Previous Save");
        if (Checkpoints.CanMove(1))
            Add(menu, Mode.Next, "QuickSLNext", "下一存档", "下一存檔", "Next Save");
    }

    private static void Add(NPauseMenu menu, Mode mode, string name, string zhs, string zht, string eng)
    {
        NPauseMenuButton? button = null;
        try
        {
            var parent = menu.GetNode<Control>("%ButtonContainer");
            var settings = parent.GetNode<NPauseMenuButton>("Settings");
            var giveUp = parent.GetNode<NPauseMenuButton>("GiveUp");
            // Copy the visuals without inheriting the settings action.
            button = (NPauseMenuButton)settings.Duplicate((int)Node.DuplicateFlags.Scripts);
            button.Name = name;
            var image = button.GetNode<TextureRect>("ButtonImage");
            if (image.Material != null) image.Material = (Material)image.Material.Duplicate();
            parent.AddChild(button);
            parent.MoveChild(button, giveUp.GetIndex());
            string text = SaveManager.Instance.SettingsSave.Language switch
            {
                "zhs" => zhs, "zht" => zht, _ => eng
            };
            button.GetNode<MegaLabel>("Label").SetTextAutoSize(text);
            button.Connect(NClickableControl.SignalName.Released,
                Callable.From<NButton>(_ => { if (giveUp.IsEnabled) Request(mode); }));
            button.Enable();
            var previous = parent.GetChild<Control>(button.GetIndex() - 1);
            button.FocusNeighborTop = previous.GetPath();
            button.FocusNeighborBottom = giveUp.GetPath();
            previous.FocusNeighborBottom = giveUp.FocusNeighborTop = button.GetPath();
            button.FocusNeighborLeft = button.FocusNeighborRight = button.GetPath();
        }
        catch (Exception ex)
        {
            button?.QueueFree();
            GD.PrintErr($"[QuickSLLite] Pause button unavailable: {ex.Message}");
        }
    }

    private static bool Allowed(Mode mode) => Available() &&
        MegaCrit.Sts2.Core.Nodes.CommonUi.NModalContainer.Instance?.OpenModal == null &&
        mode switch
        {
            Mode.Turn => TurnReplay.Ready,
            Mode.Previous => Checkpoints.CanMove(-1),
            Mode.Next => Checkpoints.CanMove(1),
            _ => true
        };

    private static void Request(Mode mode)
    {
        if (Allowed(mode)) TaskHelper.RunSafely(ReloadAsync(mode));
    }

    private static async Task ReloadAsync(Mode mode)
    {
        busy = true;
        CancelHold();
        var game = NGame.Instance!;
        var runs = RunManager.Instance;
        bool leaving = false;
        try
        {
            // Validate the checkpoint before giving up the live scene.
            var read = SaveManager.Instance.LoadRunSave();
            if (!read.Success || read.SaveData is not { } save ||
                save.Players.Count != 1 || save.SerializableRng.Seed != runs.DebugOnlyGetState()?.Rng.StringSeed)
            {
                GD.PrintErr("[QuickSLLite] No matching single-player checkpoint");
                return;
            }
            TurnReplay? replay = null;
            if (mode == Mode.Turn)
            {
                replay = TurnReplay.Plan(save);
                if (replay == null) return;
            }
            if (mode is Mode.Previous or Mode.Next)
            {
                var checkpoint = Checkpoints.Find(save, mode == Mode.Previous ? -1 : 1);
                if (checkpoint == null) return;
                save = checkpoint;
            }
            var next = RunState.FromSerializable(save);
            leaving = true;
            NRunMusicController.Instance?.StopMusic();
            runs.CleanUp();
            await runs.SetUpSavedSingleplayer(next, save);
            game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
            if (replay == null) await game.LoadRun(next, save.PreFinishedRoom);
            else await replay.Play(() => game.LoadRun(next, save.PreFinishedRoom));
            GD.Print("[QuickSLLite] Reload complete");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[QuickSLLite] Reload failed: {ex}");
            if (leaving) await game.ReturnToMainMenuAfterRun();
        }
        finally { busy = false; }
    }
}
