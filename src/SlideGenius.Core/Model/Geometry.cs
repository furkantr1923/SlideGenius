namespace SlideGenius.Core.Model;

public readonly record struct Pt(double X, double Y)
{
    public static Pt operator +(Pt a, Pt b) => new(a.X + b.X, a.Y + b.Y);
    public static Pt operator -(Pt a, Pt b) => new(a.X - b.X, a.Y - b.Y);
    public double Dist(Pt o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y));
    public Pt RotateAround(Pt c, double deg)
    {
        if (deg == 0) return this;
        double a = deg * Math.PI / 180, s = Math.Sin(a), k = Math.Cos(a), dx = X - c.X, dy = Y - c.Y;
        return new(c.X + dx * k - dy * s, c.Y + dx * s + dy * k);
    }
}
public readonly record struct Rect(double X, double Y, double W, double H)
{
    public double R => X + W; public double B => Y + H;
    public Pt Center => new(X + W / 2, Y + H / 2);
    public bool Contains(Pt p) => p.X >= X && p.X <= R && p.Y >= Y && p.Y <= B;
    public Rect Inflate(double d) => new(X - d, Y - d, W + 2 * d, H + 2 * d);
    public Rect Union(Rect o) { double x = Math.Min(X, o.X), y = Math.Min(Y, o.Y); return new(x, y, Math.Max(R, o.R) - x, Math.Max(B, o.B) - y); }
    public Rect Intersect(Rect o) { double x = Math.Max(X, o.X), y = Math.Max(Y, o.Y); return new(x, y, Math.Max(0, Math.Min(R, o.R) - x), Math.Max(0, Math.Min(B, o.B) - y)); }
    public double Area => W * H;
    public static Rect FromPoints(IEnumerable<Pt> pts)
    {
        double a = double.MaxValue, b = a, c = double.MinValue, d = c;
        foreach (var p in pts) { a = Math.Min(a, p.X); b = Math.Min(b, p.Y); c = Math.Max(c, p.X); d = Math.Max(d, p.Y); }
        return a > c ? default : new(a, b, c - a, d - b);
    }
}
