using System;
using System.Numerics;

namespace MagitekMonsters.Services;

public struct AdventureWalk
{
    public const float WalkAwayDistance = 6f;
    private Vector2? previous;
    private long sampledAt;
    private float remaining;
    private bool pending;

    public static bool IsHousingInterior(uint territory, uint? intendedUse) =>
        intendedUse == 14 || territory is 1249 or 1250 or 1251 or 1374 or 1375 or 1376;

    public void Pause() => previous = null;

    public bool Advance(Vector3 position, long now, bool hasOffer = false, bool mounted = false)
    {
        if (hasOffer != pending)
        {
            pending = hasOffer;
            previous = null;
            remaining = 0;
        }
        var current = new Vector2(position.X, position.Z);
        var elapsed = now - sampledAt;
        if (previous.HasValue && elapsed is >= 0 and < 100) return false;
        var last = previous;
        previous = current;
        sampledAt = now;
        if (!last.HasValue || elapsed is <= 0 or > 750) return false;
        var distance = Vector2.Distance(last.Value, current);
        var maxYalmsPerSecond = mounted ? 30f : 14f;
        if (!float.IsFinite(distance) || distance < .04f || distance > elapsed * maxYalmsPerSecond / 1000f + .5f) return false;
        if (remaining <= 0) remaining = hasOffer ? WalkAwayDistance : Random.Shared.Next(18, 35);
        remaining -= distance;
        return remaining <= 0;
    }
}
