using System.Diagnostics;
using Microsoft.UI.Xaml.Input;
using UnoRoadRash.ViewModels;

namespace UnoRoadRash;

public sealed partial class MainPage : Page
{
    private readonly Stopwatch _clock = new();
    private double _lastTime;

    public MainPage()
    {
        this.InitializeComponent();
        Road.Engine = ViewModel.Engine;

        // Catch keys even when a button already handled them.
        AddHandler(KeyDownEvent, new KeyEventHandler(OnKeyDown), handledEventsToo: true);
        AddHandler(KeyUpEvent, new KeyEventHandler(OnKeyUp), handledEventsToo: true);

        ViewModel.ScreenChanged += (_, _) => Focus(FocusState.Programmatic);

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public GameViewModel ViewModel { get; } = new();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _clock.Restart();
        _lastTime = 0;
        CompositionTarget.Rendering += OnRendering;

        // Take keyboard focus once the window (and any dev tooling overlays) has settled.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => Focus(FocusState.Programmatic));
    }

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus(FocusState.Pointer);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        CompositionTarget.Rendering -= OnRendering;
        _clock.Stop();
    }

    /// <summary>Game loop: one simulation step and one redraw per rendered frame.</summary>
    private void OnRendering(object? sender, object e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = now - _lastTime;
        _lastTime = now;

        ViewModel.Tick(dt);
        Road.Time = now;
        Road.Invalidate();
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel.HandleKey(e.Key, isDown: true))
            e.Handled = true;
    }

    private void OnKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel.HandleKey(e.Key, isDown: false))
            e.Handled = true;
    }
}
