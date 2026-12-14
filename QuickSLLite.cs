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
    private const ulong HoldMs = 2000;
    private static bool busy, wasDown;
    private static ulong? pressedAt;
    private static ProgressBar? meter;

    public static void Initialize()
    {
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

    private static bool SinglePlayer() =>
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
        bool down = Input.IsKeyPressed(Key.R);
        bool fresh = down && !wasDown;
        wasDown = down;
        if (!fresh && pressedAt == null) return;
        if (!down || Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Alt) ||
            Input.IsKeyPressed(Key.Meta) || Input.IsKeyPressed(Key.Shift) ||
            NGame.Instance?.GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit ||
            (fresh && !Available()))
        {
            CancelHold();
            return;
        }
        ulong now = Time.GetTicksMsec();
        if (fresh)
        {
            pressedAt = now;
            if (!GodotObject.IsInstanceValid(meter))
            {
                meter = new ProgressBar
                {
                    Name = "QuickSLHold", Size = new Vector2(112, 10), ZIndex = 1000,
                    ShowPercentage = false, MaxValue = HoldMs, MouseFilter = Control.MouseFilterEnum.Ignore
                };
                NGame.Instance!.AddChild(meter);
            }
            meter!.Show();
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
            Request();
        }
    }

    private static void AddButton(NPauseMenu menu)
    {
        if (!SinglePlayer()) return;
        NPauseMenuButton? button = null;
        try
        {
            var parent = menu.GetNode<Control>("%ButtonContainer");
            var settings = parent.GetNode<NPauseMenuButton>("Settings");
            var giveUp = parent.GetNode<NPauseMenuButton>("GiveUp");
            // Copy the visuals without inheriting the settings action.
            button = (NPauseMenuButton)settings.Duplicate((int)Node.DuplicateFlags.Scripts);
            button.Name = "QuickSLReload";
            var image = button.GetNode<TextureRect>("ButtonImage");
            if (image.Material != null) image.Material = (Material)image.Material.Duplicate();
            parent.AddChild(button);
            parent.MoveChild(button, giveUp.GetIndex());
            string text = SaveManager.Instance.SettingsSave.Language switch
            {
                "zhs" => "快速读档", "zht" => "快速讀檔", _ => "Quick Reload"
            };
            button.GetNode<MegaLabel>("Label").SetTextAutoSize(text);
            button.Connect(NClickableControl.SignalName.Released,
                Callable.From<NButton>(_ => { if (giveUp.IsEnabled) Request(); }));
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

    private static void Request()
    {
        if (Available()) TaskHelper.RunSafely(ReloadAsync());
    }

    private static async Task ReloadAsync()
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
            var next = RunState.FromSerializable(save);
            leaving = true;
            NRunMusicController.Instance?.StopMusic();
            runs.CleanUp();
            await runs.SetUpSavedSingleplayer(next, save);
            game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
            await game.LoadRun(next, save.PreFinishedRoom);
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
