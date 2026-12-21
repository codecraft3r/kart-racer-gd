using Godot;

internal static class IslandPlanter
{
	internal static ArrayMesh Build()
	{
		using var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		Color cream = new(0.95f, 0.91f, 0.83f), blush = new(0.93f, 0.80f, 0.74f), speck = new(0.75f, 0.83f, 0.75f);
		Color sand = new(0.87f, 0.78f, 0.66f), inner = new(0.45f, 0.39f, 0.35f);
		Color soil = new(0.32f, 0.23f, 0.18f), soil2 = new(0.24f, 0.17f, 0.13f);
		Color leafDeep = new(0.07f, 0.30f, 0.24f), leafMid = new(0.15f, 0.50f, 0.34f), leafTip = new(0.62f, 0.84f, 0.55f);
		Color limeDeep = new(0.28f, 0.46f, 0.18f), limeMid = new(0.48f, 0.66f, 0.28f), limeTip = new(0.84f, 0.90f, 0.52f);
		Color magenta = new(0.95f, 0.14f, 0.44f), magentaLite = new(1.00f, 0.40f, 0.60f), magentaDeep = new(0.68f, 0.06f, 0.30f);
		Color bloom = new(1.00f, 0.88f, 0.60f), stem = new(0.32f, 0.40f, 0.24f);

		const float hw = 0.90f, hd = 0.425f, h = 1.45f, t = 0.07f;
		float ix = hw - t, iz = hd - t, ih = h - 0.12f;

		// Outer walls + bottom (molded pastel clay)
		Quad(st, new(-hw,0, hd), new(hw,0, hd), new(hw,h, hd), new(-hw,h, hd), cream, speck, blush, cream);
		Quad(st, new(hw,0,-hd), new(-hw,0,-hd), new(-hw,h,-hd), new(hw,h,-hd), sand, cream, blush, sand);
		Quad(st, new(hw,0, hd), new(hw,0,-hd), new(hw,h,-hd), new(hw,h, hd), blush, cream, sand, speck);
		Quad(st, new(-hw,0,-hd), new(-hw,0, hd), new(-hw,h, hd), new(-hw,h,-hd), cream, blush, sand, cream);
		Quad(st, new(-hw,0,-hd), new(hw,0,-hd), new(hw,0, hd), new(-hw,0, hd), sand, sand, sand, sand);
		// Rim top ledge
		Quad(st, new(-hw,h,-hd), new(hw,h,-hd), new(hw,h,-iz), new(-hw,h,-iz), blush, cream, cream, blush);
		Quad(st, new(-hw,h, iz), new(hw,h, iz), new(hw,h, hd), new(-hw,h, hd), cream, blush, blush, cream);
		Quad(st, new(-hw,h,-iz), new(-hw,h, iz), new(-hw,h, hd), new(-hw,h,-hd), sand, speck, sand, sand);
		Quad(st, new(hw,h,-iz), new(hw,h,-hd), new(hw,h, hd), new(hw,h, iz), sand, sand, speck, sand);
		// Inner walls + soil
		Quad(st, new(ix,ih, iz), new(-ix,ih, iz), new(-ix,h, iz), new(ix,h, iz), inner, inner, sand, inner);
		Quad(st, new(-ix,ih,-iz), new(ix,ih,-iz), new(ix,h,-iz), new(-ix,h,-iz), inner, inner, sand, inner);
		Quad(st, new(ix,ih,-iz), new(ix,ih, iz), new(ix,h, iz), new(ix,h,-iz), inner, inner, sand, inner);
		Quad(st, new(-ix,ih, iz), new(-ix,ih,-iz), new(-ix,h,-iz), new(-ix,h, iz), inner, inner, sand, inner);
		Quad(st, new(-ix,ih,-iz), new(-ix,ih, iz), new(ix,ih, iz), new(ix,ih,-iz), soil, soil2, soil, soil2);

		// Clustered tropical straps: cool seafoam crown, warm chartreuse flank
		AddClump(st, new(0.00f, ih, 0.00f), 1.00f, leafDeep, leafMid, leafTip);
		AddClump(st, new(-0.42f, ih, 0.10f), 0.78f, leafDeep, leafMid, leafTip);
		AddClump(st, new(0.44f, ih, -0.04f), 0.72f, limeDeep, limeMid, limeTip);
		// Low blades close the clump at the soil line
		Blade(st, new(-0.18f, ih, 0.18f), new(-0.44f, ih + 0.22f, 0.30f), new(0.05f, 0f, 0.02f), leafDeep, leafTip);
		Blade(st, new(0.20f, ih, -0.14f), new(0.40f, ih + 0.20f, -0.26f), new(0.04f, 0f, 0.03f), limeDeep, limeTip);
		Blade(st, new(-0.02f, ih, -0.22f), new(-0.12f, ih + 0.26f, -0.34f), new(0.06f, 0f, 0.01f), leafDeep, leafTip);
		// Warm magenta bougainvillea bracts with cream flower eyes
		AddBougainvillea(st, new(-0.22f, ih, 0.10f), new(-0.32f, ih + 0.62f, 0.06f), 1.00f, magenta, magentaLite, magentaDeep, bloom, stem);
		AddBougainvillea(st, new(0.28f, ih, -0.04f), new(0.38f, ih + 0.54f, -0.02f), 0.86f, magenta, magentaLite, magentaDeep, bloom, stem);
		AddBougainvillea(st, new(-0.46f, ih, -0.12f), new(-0.52f, ih + 0.42f, -0.10f), 0.70f, magenta, magentaLite, magentaDeep, bloom, stem);

		st.Index();
		return st.Commit();
	}

	private static void AddClump(SurfaceTool st, Vector3 b, float s, Color deep, Color mid, Color tip)
	{
		Leaf(st, b, new Vector3(0.02f, 0.95f, 0.01f) * s, 0.16f * s, deep, mid, tip);
		Leaf(st, b, new Vector3(-0.38f, 0.70f, 0.08f) * s, 0.14f * s, mid, deep, tip);
		Leaf(st, b, new Vector3(0.42f, 0.62f, -0.06f) * s, 0.14f * s, deep, mid, tip);
		Leaf(st, b, new Vector3(-0.06f, 0.46f, 0.48f) * s, 0.12f * s, mid, deep, tip);
		Leaf(st, b, new Vector3(0.08f, 0.40f, -0.46f) * s, 0.12f * s, deep, mid, tip);
	}

	private static void Blade(SurfaceTool st, Vector3 b, Vector3 tip, Vector3 side, Color baseC, Color tipC)
	{
		Tri(st, b - side, b + side, tip, baseC, baseC, tipC);
	}

	private static void Leaf(SurfaceTool st, Vector3 b, Vector3 tipOff, float hw, Color cA, Color cB, Color tipC)
	{
		Vector3 tipP = b + tipOff, mid = b + tipOff * 0.45f, dir = tipOff.Normalized();
		Vector3 side = dir.Cross(Mathf.Abs(dir.Y) > 0.9f ? Vector3.Back : Vector3.Up).Normalized() * hw;
		Vector3 belly = side.Cross(dir).Normalized() * (hw * 0.12f);
		Vector3 l = mid - side + belly, r = mid + side + belly, l2 = mid - side - belly, r2 = mid + side - belly;
		Tri(st, b, r, tipP, cA, cB, tipC); Tri(st, b, tipP, l, cB, tipC, cA);
		Tri(st, b, tipP, r2, cA, tipC, cB); Tri(st, b, l2, tipP, cB, tipC, cA);
	}

	private static void AddBougainvillea(SurfaceTool st, Vector3 b, Vector3 top, float s,
		Color bract, Color bractLite, Color bractDeep, Color eye, Color stemC)
	{
		Vector3 w = new(0.022f, 0, 0.008f);
		Quad(st, b - w, b + w, top + w, top - w, stemC, stemC, bractDeep, bractDeep);
		Diamond(st, top, new(0.13f * s, 0, 0), new(0, 0.11f * s, 0), bract, bractLite, eye);
		Diamond(st, top, new(0, 0, 0.12f * s), new(0, 0.10f * s, 0), bractLite, bractDeep, bract);
		Diamond(st, top + new Vector3(0, 0.05f * s, 0), new(0.09f * s, 0, 0.05f * s), new(0, 0.08f * s, -0.05f * s), bractDeep, bract, bractLite);
	}

	private static void Diamond(SurfaceTool st, Vector3 c, Vector3 ax, Vector3 ay, Color eA, Color eB, Color ctr)
	{
		Vector3 p0 = c - ax, p1 = c + ay, p2 = c + ax, p3 = c - ay;
		Tri(st, p0, p1, c, eA, eB, ctr); Tri(st, c, p1, p2, ctr, eB, eA);
		Tri(st, p2, p3, c, eA, eA, ctr); Tri(st, c, p3, p0, ctr, eA, eA);
	}

	private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
	{
		st.SetColor(ca); st.AddVertex(a); st.SetColor(cb); st.AddVertex(b); st.SetColor(cc); st.AddVertex(c);
		st.SetColor(ca); st.AddVertex(a); st.SetColor(cc); st.AddVertex(c); st.SetColor(cd); st.AddVertex(d);
	}

	private static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
	{
		st.SetColor(ca); st.AddVertex(a); st.SetColor(cb); st.AddVertex(b); st.SetColor(cc); st.AddVertex(c);
	}
}
