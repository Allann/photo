using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Photo.Desktop.Infrastructure;

namespace Photo.Desktop.Controls;

/// <summary>Heart + 1–5 stars + culling flags (FavoriteRatingControl.vue). Null values mean "mixed".</summary>
public sealed class FavoriteRatingControl : StackPanel
{
    static Loc L => Loc.Instance;

    bool? _favorite;
    int? _rating;
    int? _culling;
    bool _disabled;

    public event Action<bool>? FavoriteClicked;
    public event Action<int>? RatingClicked;
    public event Action<int>? CullingClicked;

    public FavoriteRatingControl()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 2;
        Height = 24;
        Render();
    }

    public void Set(bool? favorite, int? rating, int? culling, bool disabled = false)
    {
        _favorite = favorite;
        _rating = rating;
        _culling = culling;
        _disabled = disabled;
        Render();
    }

    Button Btn(string icon, string brush, string tooltip, Action click)
    {
        var i = new Icon { Kind = icon, Width = 14, Height = 14 };
        i.Bind(Icon.ForegroundProperty, this.GetResourceObservable(_disabled ? "BaseContent30Brush" : brush));
        var b = new Button { Classes = { "sidebar" }, Margin = new Thickness(0), Padding = new Thickness(0), MinHeight = 0, Width = 24, Height = 24, HorizontalContentAlignment = HorizontalAlignment.Center, Content = i, IsEnabled = !_disabled };
        ToolTip.SetTip(b, tooltip);
        b.Click += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        return b;
    }

    Control Divider()
    {
        var d = new Border { Width = 1, Height = 16, Margin = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center };
        d.Bind(Border.BackgroundProperty, this.GetResourceObservable("BaseContent10Brush"));
        return d;
    }

    Control Mixed(string brush)
    {
        var t = new TextBlock { Text = L.Get("rating.mixed").ToUpperInvariant(), FontSize = 9, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        t.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable(brush));
        return new Border { Child = t, Padding = new Thickness(4, 1), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    }

    void Render()
    {
        Children.Clear();
        Children.Add(Btn(_favorite != false ? "heart-fill" : "heart", _favorite == true ? "ErrorBrush" : "BaseContent70Brush",
            L.Get("menu.meta.favorite"), () => FavoriteClicked?.Invoke(_favorite != true)));
        Children.Add(Divider());
        if (_rating is null && !_disabled) Children.Add(Mixed("WarningBrush"));
        for (int v = 1; v <= 5; v++)
        {
            int value = v;
            bool filled = (_rating ?? 0) >= value;
            Children.Add(Btn(filled ? "star-filled" : "star", _rating is null ? "BaseContent70Brush" : filled ? "WarningBrush" : "BaseContent30Brush",
                L.Get(ViewModels.ContentViewModel.RatingKey(value)), () => RatingClicked?.Invoke(_rating == value ? 0 : value)));
        }
        Children.Add(Divider());
        if (_culling is null && !_disabled) Children.Add(Mixed("PrimaryBrush"));
        string CullBrush(int value) => _culling is null ? "BaseContent70Brush" : _culling == value ? (value == 2 ? "ErrorBrush" : "PrimaryBrush") : "BaseContent30Brush";
        Children.Add(Btn("flag-fill", CullBrush(1), L.Get("culling.picks"), () => CullingClicked?.Invoke(1)));
        Children.Add(Btn("flag-off", CullBrush(2), L.Get("culling.rejected"), () => CullingClicked?.Invoke(2)));
        Children.Add(Btn("flag", _culling == 0 ? "BaseContent70Brush" : "BaseContent30Brush", L.Get("culling.unreviewed"), () => CullingClicked?.Invoke(0)));
    }
}
