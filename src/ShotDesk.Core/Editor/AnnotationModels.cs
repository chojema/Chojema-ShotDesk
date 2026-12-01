using SkiaSharp;

namespace ShotDesk.Core.Editor;

public enum AnnotationTool
{
    Select,
    MagicWand,
    Pan,
    Rectangle,
    Ellipse,
    Arrow,
    Line,
    Freehand,
    Text,
    Highlight,
    Blur,
    StepNumber,
    CursorStamp,
    Crop,
    Eyedropper
}

public enum CursorKind
{
    Pointer,
    Hand,
    Move,
    IBeam,
    Crosshair,
    ClickRing,
    LeftClick,
    DoubleClick,
    RightClick,
    WheelScroll
}

public abstract record AnnotationItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public SKColor StrokeColor { get; init; } = new(239, 68, 68);
    public float StrokeWidth { get; init; } = 3f;
    public abstract AnnotationItem Translate(float dx, float dy);
    public abstract SKRect GetBounds();
}

public sealed record ShapeAnnotation : AnnotationItem
{
    public required AnnotationTool Kind { get; init; } // Rectangle, Ellipse, Highlight, Blur
    public required SKRect Rect { get; init; }
    public bool Filled { get; init; }
    public int BlurPixelSize { get; init; } = 14;

    public override AnnotationItem Translate(float dx, float dy) =>
        this with { Rect = SKRect.Create(Rect.Left + dx, Rect.Top + dy, Rect.Width, Rect.Height) };

    public override SKRect GetBounds() => Rect;
}

public sealed record LineAnnotation : AnnotationItem
{
    public required bool HasArrowHead { get; init; }
    public required SKPoint Start { get; init; }
    public required SKPoint End { get; init; }

    public override AnnotationItem Translate(float dx, float dy) =>
        this with { Start = new SKPoint(Start.X + dx, Start.Y + dy), End = new SKPoint(End.X + dx, End.Y + dy) };

    public override SKRect GetBounds() => new(
        Math.Min(Start.X, End.X),
        Math.Min(Start.Y, End.Y),
        Math.Max(Start.X, End.X),
        Math.Max(Start.Y, End.Y));
}

public sealed record FreehandAnnotation : AnnotationItem
{
    public required IReadOnlyList<SKPoint> Points { get; init; }

    public override AnnotationItem Translate(float dx, float dy) =>
        this with { Points = Points.Select(p => new SKPoint(p.X + dx, p.Y + dy)).ToList() };

    public override SKRect GetBounds()
    {
        if (Points.Count == 0) return SKRect.Empty;
        float minX = Points.Min(p => p.X);
        float minY = Points.Min(p => p.Y);
        float maxX = Points.Max(p => p.X);
        float maxY = Points.Max(p => p.Y);
        return new SKRect(minX, minY, maxX, maxY);
    }
}

public sealed record TextAnnotation : AnnotationItem
{
    public required SKPoint Position { get; init; }
    public required string Text { get; init; }
    public float FontSize { get; init; } = 20f;
    public bool HasBackgroundPill { get; init; } = true;

    public override AnnotationItem Translate(float dx, float dy) =>
        this with { Position = new SKPoint(Position.X + dx, Position.Y + dy) };

    public override SKRect GetBounds()
    {
        float approxW = Math.Max(40f, Text.Length * FontSize * 0.6f);
        float approxH = FontSize * 1.4f;
        return SKRect.Create(Position.X, Position.Y - approxH, approxW, approxH);
    }
}

public sealed record StepAnnotation : AnnotationItem
{
    public required SKPoint Center { get; init; }
    public required int StepNumber { get; init; }
    public float Radius { get; init; } = 16f;

    public override AnnotationItem Translate(float dx, float dy) =>
        this with { Center = new SKPoint(Center.X + dx, Center.Y + dy) };

    public override SKRect GetBounds() =>
        SKRect.Create(Center.X - Radius, Center.Y - Radius, Radius * 2f, Radius * 2f);
}

public sealed record CursorAnnotation : AnnotationItem
{
    public required SKPoint Position { get; init; }
    public float Scale { get; init; } = 1f;
    public CursorKind Kind { get; init; } = CursorKind.Pointer;

    public override AnnotationItem Translate(float dx, float dy) =>
        this with { Position = new SKPoint(Position.X + dx, Position.Y + dy) };

    public override SKRect GetBounds()
    {
        float s = Math.Max(0.5f, Scale);
        return Kind switch
        {
            CursorKind.Move => SKRect.Create(Position.X - 13f * s, Position.Y - 13f * s, 26f * s, 26f * s),
            CursorKind.IBeam => SKRect.Create(Position.X - 7f * s, Position.Y - 13f * s, 14f * s, 26f * s),
            CursorKind.Crosshair => SKRect.Create(Position.X - 13f * s, Position.Y - 13f * s, 26f * s, 26f * s),
            CursorKind.Hand => SKRect.Create(Position.X - 8f * s, Position.Y - 2f * s, 22f * s, 25f * s),
            CursorKind.ClickRing => SKRect.Create(Position.X - 14f * s, Position.Y - 14f * s, 32f * s, 38f * s),
            CursorKind.LeftClick or CursorKind.DoubleClick or CursorKind.RightClick or CursorKind.WheelScroll =>
                SKRect.Create(Position.X - 16f * s, Position.Y - 18f * s, 34f * s, 36f * s),
            _ => SKRect.Create(Position.X - 2f * s, Position.Y - 2f * s, 18f * s, 25f * s)
        };
    }
}
