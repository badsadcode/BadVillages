using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// A port: the quay and the ground behind it, warehouses along the street, jetties, a mole with a lighthouse, cranes and
/// ships. The quay itself comes from the sketch; everything here also works for one that somebody drew.
/// </summary>
public sealed partial class Planner
{
    private Quay? _quay;

    /// <summary>Whether this is ground that belongs to the harbour, where nobody may build.</summary>
    private bool OnApron(in Obb area)
    {
        if (_quay is not { } quay || quay.Distance(area.Center) > area.Radius + Quay.Apron + 1) return false;
        foreach (var p in area.Samples(2)) if (quay.Distance(p) < Quay.Apron) return true;
        return false;
    }

    /// <summary>Level ground up to the edge of the water, deep enough for ships in front of it, and a bank down to the beach at both ends.</summary>
    /// <param name="again">Repairs what other work on the ground has done to it since.</param>
    private void ShapeQuay(bool again)
    {
        if (_quay is not { } quay || _sea is not { } sea) return;
        quay.Top = sea.Level + Quay.Height;
        _terrain.Edit((p, h) =>
        {
            if (quay.Distance(p) > 48) return h;
            var (away, beyond, inset) = quay.Near(p);
            float d = sea.Distance(p), bed = sea.Level - 2.6f;
            if (d < 0) return h + (MathF.Min(h, bed) - h) * Curve.Smooth(24, 8, away) * Curve.Smooth(0, 6, inset);
            // Below the masonry the ground falls away, so that it never shows in front of it.
            if (d < Quay.Face && beyond <= 0) return MathF.Min(h, sea.Level + Sea.Lip + (bed - sea.Level - Sea.Lip) * Curve.Smooth(1.5f, 5, inset));
            float bank = 1 + (Curve.Smooth(1, 5, d) - 1) * Curve.Smooth(0, 2, beyond);
            // Warehouses stand behind the street, and need level ground as well.
            float weight = (again ? Curve.Smooth(Quay.Apron + 3, Quay.Apron, away) : Curve.Smooth(47, 27, away)) * Curve.Smooth(10, 1, beyond) * bank;
            return h + (quay.Top - 0.07f - h) * weight;
        });
    }

    // ---------------------------------------------------------------- before the plots

    /// <summary>Jetties that start at the edge of the quay, evenly spread, so that ships have room between them.</summary>
    private void PlaceJetties(Quay quay, Sea sea)
    {
        var rng = Stream(700);
        int wanted = Math.Min((int)_recipe.Piers, (int)(quay.Length / 40 + 0.5f));
        for (int i = 0; i < wanted; i++)
        {
            float target = quay.Length * (i + 1) / (wanted + 1);
            bool main = _plan.Piers.Count == 0;
            float length = MathF.Round((main ? 22 : rng.Range(15, 20)) * 2) / 2;
            foreach (float at in Enumerable.Range(0, 15).SelectMany(k => new[] { target + k * 1.5f, target - k * 1.5f }))
            {
                if (at < 6 || at > quay.Length - 6 || quay.RunAt(at) is var (run, room) && room < 5) continue;
                var out_ = run.AxisZ;
                var area = new Obb(quay.Edge.At(at).Position + out_ * (length / 2 - 0.35f), new Vector2(PierWidth / 2 + (main ? 0.3f : 0), length / 2), run.Yaw);
                Obb? head = main ? new Obb(area.ToWorld(0, length / 2 + 1.4f), new Vector2(4.2f, 1.4f), run.Yaw) : null;
                var end = area.ToWorld(0, length / 2);
                if (!_terrain.Inside(end, 7) || sea.Distance(end) > -9 || _plan.Piers.Any(p => p.Area.Grow(9).Overlaps(area)) || _plan.Watercourses.Any(w => w.Distance(area.ToWorld(0, -length / 2)) < 6)) continue;
                _plan.Piers.Add(new Pier(area, head, quay.Top + 0.015f) { Quay = true });
                break;
            }
        }
    }

    /// <summary>From one end of the quay out to sea, a little away from the harbour, so that the harbour lies behind it.</summary>
    private void PlaceMole(Quay quay, Sea sea)
    {
        if (!_recipe.Lighthouse) return;
        Mole? best = null;
        float most = 0;
        foreach (int end in (int[])[1, -1])
        {
            var (run, at) = end > 0 ? (quay.Runs[^1], quay.Length - 3.2f) : (quay.Runs[0], 3.2f);
            if (run.Half.X < 5) continue;
            var start = quay.Edge.At(at).Position;
            // The end of the edge may lie towards local +X or -X.
            int side = Vector2.Dot(quay.Edge.At(end > 0 ? quay.Length : 0).Position - run.Center, run.AxisX) > 0 ? 1 : -1;
            foreach (float turn in (float[])[0.3f, 0.12f, 0, -0.2f])
                for (float length = Math.Clamp(quay.Length * 0.34f, 26, 46); length >= 16; length -= 3)
                {
                    float yaw = run.Yaw + side * turn;
                    var area = new Obb(Vector2.Zero, new Vector2(Quay.MoleWidth / 2, length / 2), yaw);
                    area = area with { Center = start + area.AxisZ * (length / 2 - 1.5f) };
                    var head = area.ToWorld(0, length / 2 + Mole.HeadRadius - 1.2f);
                    if (!_terrain.Inside(head, Mole.HeadRadius + 3) || sea.Distance(head) > -Mole.HeadRadius - 3 || Enumerable.Range(0, 9).Any(i => sea.Distance(area.ToWorld(0, 6 + (length / 2 - 6) * (i / 4f - 1))) is var d && i > 1 && d > -1.5f)) continue;
                    if (_plan.Piers.Any(p => p.Area.Grow(9).Overlaps(area) || p.Area.Grow(6).Distance(head) < Mole.HeadRadius) || _plan.Watercourses.Any(w => w.Distance(start) < 6)) continue;
                    float worth = length - MathF.Abs(turn - 0.3f) * 12;
                    if (worth > most) (best, most) = (new Mole(area, head, -side), worth);
                    break;
                }
        }
        quay.Mole = best;
        if (best is null) _plan.Notes.Add("No room in the water for a mole with a lighthouse.");
    }

    /// <summary>The road that runs along the quay, or the closest thing to one.</summary>
    private Polyline? QuayStreet(IReadOnlyList<Polyline> streets) => _quay is not { } quay ? null :
        streets.Select(s => (Street: s, Along: s.Points.Count(p => quay.Distance(p) < Quay.Apron + _recipe.StreetWidth * 1.5f + 10))).Where(s => s.Along > 5).OrderByDescending(s => s.Along).Select(s => s.Street).FirstOrDefault();

    // ---------------------------------------------------------------- after the ground is final

    /// <summary>The blocks, now that it is known where streams come through.</summary>
    private void BuildQuay()
    {
        if (_quay is not { } quay) return;
        quay.Pieces = [.. quay.Pieces.Where(p => !_plan.Watercourses.Any(w => w.Touches(p, 0.4f)))];
        void Put(int model, Vector2 at, float up, float yaw, Vector3? scale = null) => _plan.Instances.Add(new Instance(model, new Vector3(at.X, quay.Top + up, at.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), scale ?? Vector3.One));
        for (int i = 0; i < quay.Pieces.Count; i++)
        {
            var p = quay.Pieces[i];
            // Neighbours that meet at an angle overlap, and equal heights would flicker.
            Put(_catalog.QuayPiece(i % 2), p.ToWorld(0, p.Half.Y), i % 2 * 0.006f, p.Yaw, new Vector3(p.Half.X * 2 / Quay.PieceLength, 1, 1));
        }
        foreach (var corner in quay.Corners) if (!_plan.Watercourses.Any(w => w.Distance(corner) < Quay.CornerRadius)) Put(_catalog.QuayCorner(), corner, 0.02f, 0);
        if (quay.Mole is not { } mole) return;
        int n = Math.Max(1, (int)MathF.Round(mole.Area.Half.Y * 2 / Quay.PieceLength));
        float step = mole.Area.Half.Y * 2 / n;
        for (int i = 0; i < n; i++) Put(_catalog.MolePiece(), mole.Area.ToWorld(0, -mole.Area.Half.Y + step * (i + 0.5f)), 0.012f + i % 2 * 0.004f, mole.Area.Yaw + (mole.Shelter > 0 ? 0 : MathF.PI), new Vector3(1, 1, step / Quay.PieceLength));
        Put(_catalog.MoleHead(), mole.Head, 0.03f, mole.Area.Yaw);
        Put(_catalog.Lighthouse(), mole.Head, 0.03f, mole.Area.Yaw + MathF.PI);
        _plan.Obstacles.Add(new Obb(mole.Head, new Vector2(2.1f), mole.Area.Yaw));
        _plan.Obstacles.Add(new Obb(mole.Area.ToWorld(-mole.Shelter * (Quay.MoleWidth / 2 - 0.25f), 3), new Vector2(0.25f, mole.Area.Half.Y - 3), mole.Area.Yaw));
    }

    /// <summary>Ships alongside, cranes above them, and everything that waits to be loaded.</summary>
    private void FurnishQuay()
    {
        if (_quay is not { } quay || _sea is not { } sea) return;
        var rng = Stream(710);
        if (quay.Mole is { } mole) { _afloat.Add(mole.Area); _afloat.Add(new Obb(mole.Head, new Vector2(Mole.HeadRadius), mole.Area.Yaw)); }
        Vector2 hull = new(2.35f, 7.2f), boat = new(1.35f, 4.2f);

        // The wide stretches between the jetties belong to the large ships.
        var stops = quay.Runs.Select((_, i) => i == 0 ? 0 : quay.Edge.Closest(quay.Corners[i - 1]).Along).Append(quay.Length).Concat(_plan.Piers.Where(p => p.Quay).Select(p => quay.Edge.Closest(p.Root).Along)).Order().ToList();
        var berths = stops.Zip(stops.Skip(1)).Where(b => b.Second - b.First > 17).Select(b => (Along: (b.First + b.Second) / 2, Room: b.Second - b.First)).OrderByDescending(b => b.Room).ToList();
        int cranes = (int)_recipe.Cranes, number = 0;
        foreach (var (along, room) in berths)
        {
            var run = quay.RunAt(along).Run;
            float shift = rng.Signed() * MathF.Min(3, (room - 17) / 2), wind = rng.Chance(0.7f) ? 0 : MathF.PI;
            var edge = quay.Edge.At(along + shift).Position;
            if (rng.Chance(_recipe.Boats * 1.25f)) Float(rng, _catalog.CargoShip(number++ % 2), edge + run.AxisZ * (hull.X + 0.45f), run.Yaw + MathF.PI / 2 + wind, hull);
            if (cranes > 0 && OnQuay("Crane", edge - run.AxisZ * 3.25f, run.Yaw, new Vector2(2.1f, 2.3f))) cranes--;
        }
        // Shorter quays have no berth of that size, but may well have a crane.
        for (float s = quay.Length / 2; cranes > 0 && s < quay.Length - 4; s += 2.5f)
            foreach (float at in new[] { s, quay.Length - s })
                if (cranes > 0 && quay.RunAt(at) is var (run, room) && room > 3 && OnQuay("Crane", quay.Edge.At(at).Position - run.AxisZ * 3.25f, run.Yaw, new Vector2(2.1f, 2.3f))) cranes--;
        // Fishermen take what is left.
        for (float s = 6; s < quay.Length - 6; s += rng.Range(7, 13))
        {
            var (run, room) = quay.RunAt(s);
            bool large = rng.Chance(0.5f), wanted = rng.Chance(_recipe.Boats * 0.7f);
            var size = large ? boat : new Vector2(0.85f, 2.4f);
            string letter = rng.Chance(0.5f) ? "A" : "B";
            if (wanted && room > size.Y) Float(rng, _catalog[(large ? "FishingBoat" : "Rowboat") + letter], quay.Edge.At(s).Position + run.AxisZ * (size.X + 0.4f), run.Yaw + MathF.PI / 2 + (rng.Chance(0.5f) ? MathF.PI : 0) + rng.Signed() * 0.04f, size);
        }

        float props = _recipe.Props;
        (string Name, Vector2 Half, float Share, bool Turned)[] goods =
        [
            ("CargoCrates", new(1.15f, 0.8f), 1, true), ("CargoBarrels", new(1.05f, 0.85f), 0.8f, true), ("CargoSacks", new(0.95f, 0.7f), 0.8f, true), ("Barrel", new(0.38f, 0.38f), 0.7f, false),
            ("CargoTimber", new(2.1f, 0.6f), 0.5f, true), ("FishCrates", new(0.6f, 0.4f), 0.6f, true), ("NetPile", new(0.8f, 0.6f), 0.4f, false), ("Cart", new(0.9f, 1.9f), 0.5f, false), ("Anchor", new(0.7f, 0.5f), 0.25f, false),
        ];
        // In heaps, with room to walk between them.
        for (float s = 5; s < quay.Length - 4; s += rng.Range(6, 11))
        {
            var run = quay.RunAt(s).Run;
            float back = rng.Range(2, 6.5f);
            int count = 1 + rng.Index(3);
            for (int k = 0; k < count; k++)
            {
                var thing = goods[rng.Index(goods.Length)];
                float turn = thing.Turned ? run.Yaw + rng.Index(2) * MathF.PI + rng.Signed() * 0.18f : rng.Range(0, MathF.Tau), dx = rng.Signed() * 2.6f, dz = rng.Signed() * 1.5f;
                if (rng.Chance(props * thing.Share)) OnQuay(thing.Name, quay.Edge.At(s).Position + run.AxisX * dx - run.AxisZ * MathF.Max(1.5f, back + dz), turn, thing.Half);
            }
        }
        for (int attempt = 0; attempt < 30 && props > 0; attempt++)
            if (quay.RunAt(rng.Range(4, quay.Length - 4)) is var (run, _) && OnQuay("PortDog", run.ToWorld(rng.Signed() * (run.Half.X - 1), rng.Range(-4, 0.5f)), rng.Range(0, MathF.Tau), new Vector2(0.35f, 0.6f))) break;
        // Nothing else is left here, and nothing grows between the stones.
        _occupied.Take(p => quay.Distance(p) is var away && (away < Quay.Apron && sea.Distance(p) > -1 && quay.Near(p).Beyond < 0.5f));
    }

    /// <summary>Puts something on the stones or on the level ground behind them.</summary>
    private bool OnQuay(string model, Vector2 at, float yaw, Vector2 half)
    {
        var area = new Obb(at, half, yaw);
        if (!_terrain.Inside(at, 2) || area.Corners().Any(c => _sea!.Distance(c) < 0.3f || _quay!.Near(c).Beyond > 0) || !_occupied.Free(area)) return false;
        if (_plan.Piers.Any(p => p.Quay && new Obb(p.Root, new Vector2(1.8f, 4), p.Area.Yaw).Overlaps(area)) || _quay!.Mole is { } mole && mole.Area.Grow(1).Overlaps(area)) return false;
        _occupied.Take(area);
        _plan.Obstacles.Add(area);
        _plan.Instances.Add(new Instance(_catalog.Cargo(model), new Vector3(at.X, _quay.Top, at.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), Vector3.One));
        return true;
    }

    /// <summary>What waits in front of a warehouse.</summary>
    private void FurnishWarehouse(PlacedBuilding house, Rng rng)
    {
        var (road, _, at) = _plan.Nearest(house.Foot);
        var step = new Polyline([house.Foot, road.At(at).Position]);
        _plan.Paths.Add(step);
        _occupied.Take(step, 1.3f);
        foreach (var (name, half) in ((string, Vector2)[])[("CargoSacks", new(0.95f, 0.7f)), ("Barrel", new(0.38f, 0.38f)), ("CargoCrates", new(1.15f, 0.8f)), ("Barrel", new(0.38f, 0.38f))])
            if (rng.Chance(_recipe.Props * 0.5f)) { _catalog.Cargo(name); Against(house, name, half, rng, rng.Chance(0.6f)); }
    }
}
