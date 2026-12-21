using Godot;

/// Session palette; the body mesh is shared, its uniforms belong to one cab.
internal sealed class RivalLivery
{
    private readonly Color _paint, _trim, _sign;

    public RivalLivery(string paint, string spoiler, string sign)
    {
        _paint = new Color(paint);
        _trim = new Color(spoiler);
        _sign = new Color(sign);
    }

    public void Apply(Kart kart) => kart.SetRivalLivery(_paint, _trim, _sign);
}
