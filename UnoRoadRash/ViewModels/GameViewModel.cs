using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UnoRoadRash.Game;
using Windows.System;

namespace UnoRoadRash.ViewModels;

public enum GameScreen
{
    Menu,
    Racing,
    Paused,
    Results,
}

/// <summary>
/// Owns the race and exposes HUD state and start/pause/stop commands to the UI.
/// </summary>
public partial class GameViewModel : ObservableObject
{
    private double _finishDelay;

    public RaceEngine Engine { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMenuVisible), nameof(IsHudVisible), nameof(IsPauseVisible), nameof(IsResultsVisible))]
    private GameScreen _screen = GameScreen.Menu;

    public bool IsMenuVisible => Screen == GameScreen.Menu;
    public bool IsHudVisible => Screen is GameScreen.Racing or GameScreen.Paused;
    public bool IsPauseVisible => Screen == GameScreen.Paused;
    public bool IsResultsVisible => Screen == GameScreen.Results;

    [ObservableProperty] private string _speed = "0";
    [ObservableProperty] private string _place = "8";
    [ObservableProperty] private string _placeSuffix = "th";
    [ObservableProperty] private string _racerCount = "/ 8";
    [ObservableProperty] private string _raceTime = "0:00.0";
    [ObservableProperty] private double _health = 100;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _knockouts = "0";
    [ObservableProperty] private bool _hasRival;
    [ObservableProperty] private string _rivalName = "";
    [ObservableProperty] private double _rivalHealth = 100;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _hasMessage;
    [ObservableProperty] private string _countdown = "";
    [ObservableProperty] private bool _isCountingDown;

    [ObservableProperty] private string _resultTitle = "";
    [ObservableProperty] private string _resultPlace = "";
    [ObservableProperty] private string _resultTime = "";
    [ObservableProperty] private string _resultKnockouts = "";
    [ObservableProperty] private string _resultFlavor = "";

    /// <summary>Raised when the screen changes so the view can reclaim keyboard focus.</summary>
    public event EventHandler? ScreenChanged;

    partial void OnScreenChanged(GameScreen value) => ScreenChanged?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void StartRace()
    {
        Engine.Reset();
        ClearInput();
        _finishDelay = 0;
        RefreshHud();
        Screen = GameScreen.Racing;
    }

    [RelayCommand]
    private void Pause()
    {
        if (Screen == GameScreen.Racing)
        {
            ClearInput();
            Screen = GameScreen.Paused;
        }
    }

    [RelayCommand]
    private void Resume()
    {
        if (Screen == GameScreen.Paused)
            Screen = GameScreen.Racing;
    }

    [RelayCommand]
    private void StopRace()
    {
        Engine.Reset();
        ClearInput();
        RefreshHud();
        Screen = GameScreen.Menu;
    }

    /// <summary>Advances the simulation one frame.</summary>
    public void Tick(double dt)
    {
        if (Screen != GameScreen.Racing)
            return;

        Engine.Update(dt);
        RefreshHud();

        if (Engine.Phase == RacePhase.Finished)
        {
            _finishDelay += dt;
            if (_finishDelay > 3.2)
                ShowResults();
        }
    }

    /// <summary>Maps keyboard input to bike controls and menu actions. Returns true if handled.</summary>
    public bool HandleKey(VirtualKey key, bool isDown)
    {
        var input = Engine.Input;
        switch (key)
        {
            case VirtualKey.Left:
                input.Left = isDown;
                return true;
            case VirtualKey.Right:
                input.Right = isDown;
                return true;
            case VirtualKey.Down:
                input.Brake = isDown;
                return true;
            // Kicks latch on key-down; the engine clears them once thrown.
            case VirtualKey.Z:
            case VirtualKey.A:
                if (isDown && Screen == GameScreen.Racing)
                    input.KickLeft = true;
                return true;
            case VirtualKey.X:
            case VirtualKey.D:
                if (isDown && Screen == GameScreen.Racing)
                    input.KickRight = true;
                return true;
        }

        if (!isDown)
            return false;

        switch (key)
        {
            case VirtualKey.Enter:
                if (Screen is GameScreen.Menu or GameScreen.Results)
                    StartRace();
                else if (Screen == GameScreen.Paused)
                    Resume();
                return true;
            case VirtualKey.Escape:
            case VirtualKey.P:
            case VirtualKey.Space:
                if (Screen == GameScreen.Racing)
                    Pause();
                else if (Screen == GameScreen.Paused)
                    Resume();
                return true;
            case VirtualKey.Q:
                if (Screen == GameScreen.Paused)
                    StopRace();
                return true;
        }
        return false;
    }

    private void ClearInput()
    {
        var input = Engine.Input;
        input.Left = input.Right = input.Brake = input.KickLeft = input.KickRight = false;
    }

    private void RefreshHud()
    {
        var e = Engine;
        var p = e.Player;

        Speed = ((int)Math.Round(p.Speed / RaceEngine.MaxSpeed * RaceEngine.TopMph)).ToString();
        var place = e.Place;
        Place = place.ToString();
        PlaceSuffix = Ordinal(place);
        RacerCount = $"/ {e.RacerCount}";
        RaceTime = FormatTime(e.RaceTime);
        Health = Math.Clamp(p.IsCrashed ? 0 : p.Health, 0, 100);
        Progress = e.Progress * 100;
        Knockouts = e.Knockouts.ToString();

        var rival = e.NearestRival;
        HasRival = rival is not null;
        if (rival is not null)
        {
            RivalName = rival.Name.ToUpperInvariant();
            RivalHealth = Math.Clamp(rival.IsCrashed ? 0 : rival.Health, 0, 100);
        }

        IsCountingDown = e.Phase == RacePhase.Countdown;
        Countdown = IsCountingDown ? Math.Ceiling(e.CountdownRemaining).ToString() : "";

        HasMessage = e.MessageTime > 0 && !IsCountingDown;
        Message = HasMessage ? e.Message : "";
    }

    private void ShowResults()
    {
        var e = Engine;
        var place = e.FinishPlace;
        ResultTitle = place switch
        {
            1 => "YOU WON THE RACE!",
            <= 3 => "ON THE PODIUM",
            _ => "RACE OVER",
        };
        ResultPlace = $"{place}{Ordinal(place)} PLACE";
        ResultTime = FormatTime(e.Player.FinishTime);
        ResultKnockouts = e.Knockouts.ToString();
        ResultFlavor = place switch
        {
            1 => "The Pacific Coast is yours. Nobody touches your boots today.",
            <= 3 => "Respectable. The pack will remember that paint you traded.",
            <= 5 => "Middle of the pack. Kick harder, brake less.",
            _ => "Eating dust. Maybe stay on the asphalt next time?",
        };
        Screen = GameScreen.Results;
    }

    private static string Ordinal(int n) => (n % 100) switch
    {
        11 or 12 or 13 => "th",
        _ => (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" },
    };

    private static string FormatTime(double seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 100}";
    }
}
