namespace DiabloDefenceRemastered.Core.Sim.Projectiles;

/// <summary>노바의 충돌·그림이 공유하는 2:1 지면 좌표.</summary>
public static class NovaWave
{
    public static bool IsTarget(Projectile p) => p.Faction == Faction.Hero && p.Motion == MotionKind.NovaRing;
    public static Vector2 Offset(float radius, float angle) => new(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius * 0.5f);
    public static float Distance(Vector2 delta) => new Vector2(delta.X, delta.Y * 2f).Length();
    public static float BodyReach(Vector2 delta, float radius)
    {
        var length = Distance(delta);
        if (length < 1e-5f) return radius * 2f;
        var normal = new Vector2(delta.X, delta.Y * 4f) / length;
        return radius * normal.Length();
    }
    public static float Radius(Projectile p, float interpolation) =>
        p.NovaPreviousRadius + (p.NovaRadius - p.NovaPreviousRadius) * Math.Clamp(interpolation, 0f, 1f);
}
