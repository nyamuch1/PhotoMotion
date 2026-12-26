using System.Windows;
using ToggleButton = System.Windows.Controls.Primitives.ToggleButton;

namespace PhotoMotion.P0;

internal sealed class SourceToggle : ToggleButton
{
    public event RoutedEventHandler? UserToggled;

    protected override void OnToggle()
    {
        base.OnToggle();
        UserToggled?.Invoke(this, new RoutedEventArgs());
    }
}
