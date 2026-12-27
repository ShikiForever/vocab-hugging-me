using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace VocabHuggingMe.Windows;

public partial class SettingsWindow
{
    void RifeChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_initializing || RifeMode.SelectedIndex<0)return;
        int factor=1<<RifeMode.SelectedIndex;
        if(_config.RifeFactor==factor)return;
        _config.RifeFactor=factor;
        _onAppearanceChanged();
    }
    void DecorationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || Decoration.SelectedIndex < 0) return;
        _config.NecoEnabled = Decoration.SelectedIndex == 2;
        if (!_config.NecoEnabled) _config.SnowEnabled = Decoration.SelectedIndex == 1;
        UpdateNecoHint();
        _onAppearanceChanged();
    }
    void UpdateNecoHint() =>
        NecoHint.Visibility = _config.NecoEnabled ? Visibility.Visible : Visibility.Collapsed;
}

public partial class OverlayWindow
{
    public double CompanionExtra { get; private set; }
    readonly DispatcherTimer _motion = new() { Interval = TimeSpan.FromMilliseconds(60) };
    bool _necoConfigured;
    long _tick;
    void ConfigureCompanion()
    {
        if (_necoConfigured == _config.NecoEnabled) return;
        _necoConfigured = _config.NecoEnabled;
        SetRenderClock(false);
        EndPoseTransition();
        _motion.Stop(); _motion.Tick -= MoveCompanion;
        Companion.Source = null;
        double baseHeight = Height - CompanionExtra;
        double baseTop = Top + NecoLift;
        NecoLift = _config.NecoEnabled && double.IsFinite(baseTop) ? Math.Clamp(baseTop, 0, NecoHeight - SnowBandHeight) : 0;
        if (double.IsFinite(baseTop)) Top = baseTop - NecoLift;
        CompanionExtra = _config.NecoEnabled ? NecoHeight - SnowBandHeight : 0;
        if (double.IsFinite(baseHeight)) Height = baseHeight + CompanionExtra;
        Companion.RenderTransform = System.Windows.Media.Transform.Identity;
        if (_config.NecoEnabled)
        {
            StartNeco();
            _motion.Tick += MoveCompanion;
            UpdateCompanionTimer();
            return;
        }
        Affection.Visibility = Companion.Visibility = Visibility.Collapsed;
    }
    void UpdateCompanionTimer()
    {
        _tick = Environment.TickCount64;
        lastPoseTick=System.Diagnostics.Stopwatch.GetTimestamp();
        if(!IsVisible)SetRenderClock(false);
        if (_config.NecoEnabled && !IsVisible) ResetNeco();
        if (_config.NecoEnabled && IsVisible && art[26]!=null && !_motion.IsEnabled)InitializeOutfit();
        _motion.IsEnabled = IsVisible && _config.NecoEnabled;
    }
    long lastPoseTick;
    bool renderingNeco;
    void SetRenderClock(bool enable)
    {
        enable &= IsVisible && _config.NecoEnabled && _motion.IsEnabled;
        if(enable==renderingNeco)return;
        renderingNeco=enable;
        if(enable){
            lastPoseTick=System.Diagnostics.Stopwatch.GetTimestamp();
            System.Windows.Media.CompositionTarget.Rendering+=RenderNeco;
        }else System.Windows.Media.CompositionTarget.Rendering-=RenderNeco;
    }
    void RenderNeco(object? sender,EventArgs args)=>AdvanceNeco();
    void AdvanceNeco()
    {
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        double dt=System.Diagnostics.Stopwatch.GetElapsedTime(lastPoseTick,now).TotalMilliseconds;
        if(dt<1)return;
        lastPoseTick=now;
        AnimateNeco(Math.Min(dt,65));
        SetRenderClock(rifeStrip!=null || transitionLeft>0 || (heartMs>0 || walking || changing || nodPending || nodding ||
            riseIndex!=0 || wantsGear!=wearingGear || sequence.Count!=0));
    }
    void MoveCompanion(object? sender, EventArgs e)
    {
        long now = Environment.TickCount64;
        double dt = Math.Clamp(now - _tick, 0, 100); _tick = now;
        if (_config.NecoEnabled) {
            SampleOutput(dt);
            // Sleep timer also covers a suspended compositor (e.g. remote desktop).
            if(!renderingNeco || System.Diagnostics.Stopwatch.GetElapsedTime(lastPoseTick).TotalMilliseconds>65)
                AdvanceNeco();
        }
    }
}
