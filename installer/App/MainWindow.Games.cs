using System.Diagnostics;
using System.Windows;

namespace MCoop;

public partial class MainWindow
{
    private enum Phase { Waiting, Running, Closing, Stalled, Killing }
    private sealed class Run(Profile profile, bool direct)
    {
        public Profile Profile { get; } = profile;
        public bool Borderless { get; init; }
        public GameInstance? Game { get; set; }
        public CancellationTokenSource Cancel { get; } = new();
        public Phase Phase { get; set; }
        public long CloseRequested { get; set; }
        public string Detail { get; set; } = direct ? "Waiting for Minecraft…" : $"Select this profile in {profile.Launcher} and click Play.";
    }

    private readonly Dictionary<string, Run> games = new(StringComparer.OrdinalIgnoreCase);
    private IEnumerable<Plan> IdleProfiles => result.Plans.Where(p => !games.ContainsKey(p.Profile.Folder));
    private void ShowRun(Run run, string detail)
    {
        run.Detail = detail;
        if (!IsLoaded || installing || launching || scanning != null) return;
        Message($"{run.Profile.Name}  •  {detail}");
        Render();
    }

    private async Task ObserveGame(Run run, LaunchWatch monitor, long requested)
    {
        var token = run.Cancel.Token;
        var elapsed = Stopwatch.StartNew();
        bool ready = false;
        string end = "Stopped waiting. Minecraft can continue starting.";
        try
        {
            while (elapsed.Elapsed < TimeSpan.FromMinutes(5))
            {
                await Task.Delay(1100, token);
                var state = await Task.Run(monitor.Poll, token);
                token.ThrowIfCancellationRequested();
                if (state == LaunchState.Crashed) { end = "Minecraft crashed. Check crash-reports."; return; }
                ready |= state == LaunchState.MenuReady;
                if (state == LaunchState.Waiting) continue;
                run.Game = await Task.Run(() => GameInstance.Find(run.Profile, requested, ready), token);
                token.ThrowIfCancellationRequested();
                if (run.Game != null) break;
                string status = ready ? "Co-op Worlds loaded. Verifying the game process…" : "Minecraft is starting…";
                if (run.Detail != status) ShowRun(run, status);
            }
            if (run.Game == null)
            {
                end = "Could not verify one game process. Close the game from Minecraft.";
                return;
            }
            run.Phase = Phase.Running;
            if (!editorOpen && IntegratedPrism.Default.Owns(run.Profile)) RuntimeLayer.Visibility = Visibility.Hidden;
            ShowRun(run, ready ? "Co-op Worlds loaded" : "Minecraft running");
            int windowAttempts=0;
            bool needsFrame=run.Borderless;
            while (!run.Game.Exited)
            {
                await Task.Delay(750, token);
                if (needsFrame && run.Phase==Phase.Running)
                {
                    if (await Task.Run(run.Game.TryBorderless,token)) needsFrame=false;
                    else if (++windowAttempts>=80)
                    {
                        needsFrame=false;
                        ShowRun(run,"Could not change the game window. Check the display mode.");
                    }
                }
                if (run.Phase == Phase.Closing && Environment.TickCount64 - run.CloseRequested >= 10000 && !run.Game.Exited)
                {
                    run.Phase = Phase.Stalled;
                    ShowRun(run, "Still closing. Wait for saves to finish or force quit if frozen.");
                }
                if (run.Phase == Phase.Running && !ready && elapsed.Elapsed < TimeSpan.FromMinutes(5))
                {
                    var status = await Task.Run(monitor.Poll, token);
                    if (status == LaunchState.MenuReady && run.Phase == Phase.Running)
                    {
                        ready = true;
                        ShowRun(run, "Co-op Worlds loaded");
                    }
                }
            }
            end = run.Phase == Phase.Killing ? "Minecraft was force quit." : "Minecraft has closed.";
            if (run.Phase == Phase.Running && (await Task.Run(monitor.Poll)) == LaunchState.Crashed)
                end = "Minecraft crashed. Check crash-reports.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { end = $"Could not track this game. {ex.Message}"; }
        finally
        {
            games.Remove(run.Profile.Folder);
            run.Game?.Dispose();
            run.Cancel.Dispose();
            ShowRun(run, end);
        }
    }

    private void GameClick(object sender, RoutedEventArgs e)
    {
        var row = (Row)((FrameworkElement)sender).DataContext;
        if (!games.TryGetValue(row.Folder, out var run) || run != row.Session || run.Phase != row.Snapshot) return;
        if (run.Phase == Phase.Waiting) { run.Cancel.Cancel(); return; }
        var game = run.Game;
        if (game == null) return;
        try
        {
            if (game.Exited) return;
            if (run.Phase == Phase.Running)
            {
                run.CloseRequested = Environment.TickCount64;
                run.Phase = game.RequestClose() ? Phase.Closing : Phase.Stalled;
                ShowRun(run, run.Phase == Phase.Closing ? "Closing Minecraft. Waiting for saves…"
                    : "No responsive game window. Force quit only if frozen.");
            }
            else if (run.Phase == Phase.Stalled)
            {
                if (MessageBox.Show(this, $"Force quit {row.Name} (PID {game.Id})?\n{row.Folder}\n\n" +
                    "Unsaved progress can be lost and a world save can be damaged. Connected players will disconnect.",
                    "Force quit Minecraft?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;
                // The game might have exited or been relaunched while the dialog was open.
                if (games.GetValueOrDefault(row.Folder) != run || game.Exited) return;
                game.ForceQuit();
                run.Phase = Phase.Killing;
                ShowRun(run, "Waiting for the game process to exit…");
            }
        }
        catch (Exception ex)
        {
            if (games.GetValueOrDefault(row.Folder) != run) return;
            run.Phase = Phase.Stalled;
            ShowRun(run, $"Could not close this instance. {ex.Message}");
        }
    }
}
