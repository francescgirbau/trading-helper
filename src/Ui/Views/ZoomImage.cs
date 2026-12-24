using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace TradingHelper.App.Views;

/// <summary>Una imatge que es pot apropar amb la roda o amb dos dits i moure arrossegant-la. Dos clics l'apropen o la tornen a encaixar.</summary>
public sealed class ZoomImage : Control
{
    public static readonly StyledProperty<Bitmap?> SourceProperty = AvaloniaProperty.Register<ZoomImage, Bitmap?>(nameof(Source));

    private readonly PanZoom _gestures;
    private Vector _offset;

    static ZoomImage()
    {
        AffectsRender<ZoomImage>(SourceProperty);
        ClipToBoundsProperty.OverrideDefaultValue<ZoomImage>(true);
        SourceProperty.Changed.AddClassHandler<ZoomImage>((c, _) => (c.Scale, c._offset) = (1, default));
    }

    public ZoomImage()
    {
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
        _gestures = new(d => { _offset += d; InvalidateVisual(); }, ZoomAt);
        DoubleTapped += (_, e) => ZoomAt(e.GetPosition(this), Scale > 1 ? 1 / Scale : 2.5);
    }

    public Bitmap? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    /// <summary>1 vol dir que la imatge sencera hi cap justa.</summary>
    internal double Scale { get; private set; } = 1;

    private void ZoomAt(Point p, double factor)
    {
        var scale = Math.Clamp(Scale * factor, 1, 10);
        // El punt de sota el ratolí o els dits es queda al seu lloc.
        var fromCenter = p - new Rect(Bounds.Size).Center;
        _offset = fromCenter - (fromCenter - _offset) * (scale / Scale);
        Scale = scale;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) => _gestures.Pressed(e.Pointer.Id, e.GetPosition(this));
    protected override void OnPointerMoved(PointerEventArgs e) => _gestures.Moved(e.Pointer.Id, e.GetPosition(this));
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _gestures.Released(e.Pointer.Id);
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => _gestures.Released(e.Pointer.Id);
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) => _gestures.Wheel(e, this);

    public override void Render(DrawingContext g)
    {
        g.FillRectangle(Brushes.White, new Rect(Bounds.Size)); // també fa que tota la superfície rebi el ratolí
        if (Source is not { } image) return;
        var size = image.Size * (Math.Min(Bounds.Width / image.Size.Width, Bounds.Height / image.Size.Height) * Scale);
        // La imatge no pot sortir de la pantalla: com a molt, fins a la vora.
        double mx = Math.Max(0, (size.Width - Bounds.Width) / 2), my = Math.Max(0, (size.Height - Bounds.Height) / 2);
        _offset = new(Math.Clamp(_offset.X, -mx, mx), Math.Clamp(_offset.Y, -my, my));
        g.DrawImage(image, new Rect(new Point((Bounds.Width - size.Width) / 2, (Bounds.Height - size.Height) / 2) + _offset, size));
    }
}
