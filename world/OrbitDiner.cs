using Godot;

/// <summary>
/// 1950s tropical drive-in diner landmark. Single unshaded, double-sided,
/// vertex-color surface (no material). Caller applies HighwayBeacons.SignalMaterial.
/// Front faces local -Z. Origin at ground center.
/// </summary>
internal static class OrbitDiner
{
	private const float HW = 6.0f;
	private const float HD = 5.0f;
	private const float H = 6.0f;
	private static readonly Color chromeDark = new("9aa7b8");

	internal static ArrayMesh Build()
	{
		using var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);

		Color wall = new("f6d9c8"), wallLite = new("ffe9dc"), wallDark = new("d9a895"), wallShade = new("e8c2b2");
		Color tile = new("a9ddd8"), tileDark = new("6fb8b4");
		Color trim = new("f4f1ea"), chrome = new("d7dde6");
		Color pink = new("ff5fa2"), pinkLite = new("ff9ec8"), pinkDark = new("c83a78");
		Color glass = new("ffc857"), glassDark = new("b96a24");
		Color amber = new("ffc35c"), amberHot = new("fff0c4");
		Color door = new("7fd8d0"), doorDark = new("3f9f98");
		Color roof = new("d8b7aa"), roofDark = new("b58e83");
		Color checkerA = new("fff6ee"), checkerB = new("3b2f3f");
		Color awning = new("ffb3a7"), awningDark = new("e07a78");

		// Shell
		Quad(st,V(-HW,0,-HD),V(HW,0,-HD),V(HW,H,-HD),V(-HW,H,-HD), wallDark,wallDark,wallLite,wallLite);
		Quad(st,V(HW,0,HD),V(-HW,0,HD),V(-HW,H,HD),V(HW,H,HD), wallDark,wallDark,wallLite,wallLite);
		Quad(st,V(-HW,0,HD),V(-HW,0,-HD),V(-HW,H,-HD),V(-HW,H,HD), wallShade,wallShade,wall,wall);
		Quad(st,V(HW,0,-HD),V(HW,0,HD),V(HW,H,HD),V(HW,H,-HD), wallLite,wallLite,wall,wall);
		Quad(st,V(-HW,H,-HD),V(HW,H,-HD),V(HW,H,HD),V(-HW,H,HD), roof,roof,roofDark,roofDark);

		// Pastel tile base band
		HStrip(st,-HW,HW,0f,1.1f,-HD-0.02f,tileDark,tile);
		HStrip(st,HW,-HW,0f,1.1f,HD+0.02f,tileDark,tile);
		VSideStrip(st,-HW-0.02f,0f,1.1f,-HD,HD,-1,tileDark,tile);
		VSideStrip(st, HW+0.02f,0f,1.1f,-HD,HD, 1,tileDark,tile);

		// Warm plinth spill: low amber light anchors the storefront.
		HStrip(st,-HW,HW,0.02f,0.24f,-HD-0.05f,amber,amberHot);
		HStrip(st,HW,-HW,0.02f,0.24f,HD+0.05f,amber,amberHot);
		VSideStrip(st,-HW-0.05f,0.02f,0.24f,-HD,HD,-1,amber,amberHot);
		VSideStrip(st, HW+0.05f,0.02f,0.24f,-HD,HD, 1,amber,amberHot);

		// Checker stripe + chrome trims (front)
		for(int i=0;i<12;i++){ float x0=-4.8f+i*0.8f; Color c=(i%2==0)?checkerA:checkerB; Quad(st,V(x0,1.15f,-HD-0.03f),V(x0+0.8f,1.15f,-HD-0.03f),V(x0+0.8f,1.55f,-HD-0.03f),V(x0,1.55f,-HD-0.03f),c,c,c,c); }
		HStrip(st,-HW,HW,1.55f,1.63f,-HD-0.04f,chrome,chrome);
		HStrip(st,-HW,HW,5.75f,5.85f,-HD-0.04f,chromeDark,chrome);

		// Entrance (recessed)
		AddEntrance(st, door, doorDark, chrome, trim, glass, glassDark);
		// Booth windows
		AddBoothWindow(st,-3.6f,2.0f,2.2f,2.0f,-HD-0.03f,glass,glassDark,chrome,trim,awning,awningDark);
		AddBoothWindow(st, 3.6f,2.0f,2.2f,2.0f,-HD-0.03f,glass,glassDark,chrome,trim,awning,awningDark);
		// Side windows + neon accent
		AddSideWindow(st,-1,-2.2f,2.2f,glass,glassDark,chrome);
		AddSideWindow(st,-1, 2.2f,2.2f,glass,glassDark,chrome);
		AddSideWindow(st, 1,-2.2f,2.2f,glass,glassDark,chrome);
		AddSideWindow(st, 1, 2.2f,2.2f,glass,glassDark,chrome);
		Color neon=new("ff8fbe");
		Quad(st,V(HW+0.03f,1.75f,-HD+0.4f),V(HW+0.03f,1.75f,HD-0.4f),V(HW+0.03f,1.82f,HD-0.4f),V(HW+0.03f,1.82f,-HD+0.4f),neon,neon,neon,neon);
		Quad(st,V(-HW-0.03f,1.75f,HD-0.4f),V(-HW-0.03f,1.75f,-HD+0.4f),V(-HW-0.03f,1.82f,-HD+0.4f),V(-HW-0.03f,1.82f,HD-0.4f),neon,neon,neon,neon);
		// Back details
		Quad(st,V(0.7f,0,HD+0.02f),V(-0.7f,0,HD+0.02f),V(-0.7f,2.5f,HD+0.02f),V(0.7f,2.5f,HD+0.02f),doorDark,doorDark,door,door);
		AddBackWindow(st,-3.6f,2.4f,glass,glassDark,chrome);
		AddBackWindow(st, 3.6f,2.4f,glass,glassDark,chrome);
		HStrip(st,HW,-HW,1.2f,1.35f,HD+0.03f,tileDark,tile);
		HStrip(st,HW,-HW,5.7f,5.82f,HD+0.03f,pinkDark,pink);

		// Cornice, posts, burger
		AddCornice(st,pink,pinkLite,pinkDark,chrome,chromeDark);
		AddCurvedDeck(st,trim,pink,pinkLite,pinkDark,amber,amberHot);
		Box(st,V(-HW+0.03f,0,-HD-0.27f),V(-HW+0.21f,H+0.1f,-HD-0.09f),chromeDark,chrome,chromeDark);
		Box(st,V( HW-0.21f,0,-HD-0.27f),V( HW-0.03f,H+0.1f,-HD-0.09f),chromeDark,chrome,chromeDark);
		AddBurger(st);
		AddBrandBurst(st,checkerB,pink,pinkLite);

		// Coastal upgrade: roofline, entrance framing, lobby warmth, sunshades.
		AddRooflineAccent(st,pink,pinkLite,pinkDark,chrome,chromeDark);
		AddEntranceFrame(st,door,doorDark,chrome,trim,glass,glassDark,pink,pinkLite,pinkDark);
		AddLobbyWarmth(st,door,doorDark,glass,glassDark,amber,amberHot);
		AddSunshadeLayers(st,glass,glassDark,chrome,trim,awning,awningDark);

		st.Index();
		return st.Commit();
	}

	private static Vector3 V(float x,float y,float z) => new(x,y,z);

	private static void AddEntrance(SurfaceTool st, Color door, Color doorDark, Color chrome, Color trim, Color glass, Color glassDark)
	{
		float x0=-1.25f,x1=1.25f,y1=3.2f,zf=-HD-0.03f;
		Color inset=new("5a3f46"), insetHi=new("7a5660");
		// inset surround (suggests depth) + door panels on facade
		Quad(st,V(x0,0,zf+0.01f),V(x1,0,zf+0.01f),V(x1,y1,zf+0.01f),V(x0,y1,zf+0.01f),inset,inset,insetHi,insetHi);
		Quad(st,V(x0+0.1f,0.02f,zf),V(-0.04f,0.02f,zf),V(-0.04f,y1-0.1f,zf),V(x0+0.1f,y1-0.1f,zf),doorDark,doorDark,door,door);
		Quad(st,V(0.04f,0.02f,zf),V(x1-0.1f,0.02f,zf),V(x1-0.1f,y1-0.1f,zf),V(0.04f,y1-0.1f,zf),doorDark,doorDark,door,door);
		Frame(st,x0-0.1f,0,x1+0.1f,y1+0.1f,zf-0.01f,0.1f,chrome,trim);
		Quad(st,V(x0+0.1f,y1+0.18f,zf-0.01f),V(x1-0.1f,y1+0.18f,zf-0.01f),V(x1-0.1f,y1+0.75f,zf-0.01f),V(x0+0.1f,y1+0.75f,zf-0.01f),glassDark,glassDark,glass,glass);
		Frame(st,x0+0.02f,y1+0.1f,x1-0.02f,y1+0.82f,zf-0.02f,0.08f,chrome,chromeDark);
	}

	private static void AddBoothWindow(SurfaceTool st,float cx,float y0,float w,float h,float z,Color glass,Color glassDark,Color chrome,Color trim,Color awning,Color awningDark)
	{
		float x0=cx-w*0.5f,x1=cx+w*0.5f,y1=y0+h;
		Quad(st,V(x0-0.1f,y0-0.1f,z),V(x1+0.1f,y0-0.1f,z),V(x1+0.1f,y1+0.1f,z),V(x0-0.1f,y1+0.1f,z),chromeDark,chromeDark,chrome,chrome);
		Quad(st,V(x0,y0,z-0.01f),V(x1,y0,z-0.01f),V(x1,y1,z-0.01f),V(x0,y1,z-0.01f),glassDark,new Color("f0a85a"),glass,glass);
		HStrip(st,x0,x1,y0+h*0.5f-0.03f,y0+h*0.5f+0.03f,z-0.02f,trim,trim);
		HStrip(st,cx-0.03f,cx+0.03f,y0,y1,z-0.02f,trim,trim);
		Box(st,V(x0-0.15f,y0-0.16f,z-0.18f),V(x1+0.15f,y0-0.06f,z+0.06f),chromeDark,chrome,chromeDark);
		Quad(st,V(x0-0.2f,y1+0.28f,z-0.55f),V(x1+0.2f,y1+0.28f,z-0.55f),V(x1+0.2f,y1+0.28f,z+0.06f),V(x0-0.2f,y1+0.28f,z+0.06f),awning,awning,awningDark,awningDark);
		Quad(st,V(x0-0.2f,y1+0.12f,z-0.55f),V(x1+0.2f,y1+0.12f,z-0.55f),V(x1+0.2f,y1+0.28f,z-0.55f),V(x0-0.2f,y1+0.28f,z-0.55f),awningDark,awningDark,awning,awning);
		HStrip(st,x0-0.15f,x1+0.15f,y1+0.14f,y1+0.18f,z-0.56f,trim,trim);
	}

	private static void AddSideWindow(SurfaceTool st,int side,float zc,float y0,Color glass,Color glassDark,Color chrome)
	{
		float xo=side*0.02f, x=HW*side, z0=zc-0.85f, z1=zc+0.85f, y1=y0+1.5f;
		if (side>0)
		{
			Quad(st,V(x+xo,y0-0.08f,z0-0.08f),V(x+xo,y0-0.08f,z1+0.08f),V(x+xo,y1+0.08f,z1+0.08f),V(x+xo,y1+0.08f,z0-0.08f),chromeDark,chromeDark,chrome,chrome);
			Quad(st,V(x+xo+0.005f,y0,z0),V(x+xo+0.005f,y0,z1),V(x+xo+0.005f,y1,z1),V(x+xo+0.005f,y1,z0),glassDark,glassDark,glass,glass);
		}
		else
		{
			Quad(st,V(x+xo,y0-0.08f,z1+0.08f),V(x+xo,y0-0.08f,z0-0.08f),V(x+xo,y1+0.08f,z0-0.08f),V(x+xo,y1+0.08f,z1+0.08f),chromeDark,chromeDark,chrome,chrome);
			Quad(st,V(x+xo-0.005f,y0,z1),V(x+xo-0.005f,y0,z0),V(x+xo-0.005f,y1,z0),V(x+xo-0.005f,y1,z1),glassDark,glassDark,glass,glass);
		}
	}

	private static void AddBackWindow(SurfaceTool st,float cx,float y0,Color glass,Color glassDark,Color chrome)
	{
		float z=HD+0.03f;
		Quad(st,V(cx+0.8f,y0,z),V(cx-0.8f,y0,z),V(cx-0.8f,y0+1.1f,z),V(cx+0.8f,y0+1.1f,z),glassDark,glassDark,glass,glass);
		FrameBack(st,cx-0.86f,y0-0.06f,cx+0.86f,y0+1.16f,z+0.005f,0.06f,chrome);
	}

	private static void AddCornice(SurfaceTool st, Color pink, Color pinkLite, Color pinkDark, Color chrome, Color chromeDark)
	{
		Box(st,V(-HW-0.2f,H-0.1f,-HD-0.75f),V(HW+0.2f,H+0.45f,-HD+0.25f),pink,pinkLite,pinkDark);
		Box(st,V(-HW-0.25f,H+0.45f,-HD-0.80f),V(HW+0.25f,H+0.55f,-HD+0.30f),chromeDark,chrome,chromeDark);
		HStrip(st,-HW-0.15f,HW+0.15f,H-0.02f,H+0.06f,-HD-0.78f,pinkLite,pinkLite);
		AddWing(st,-1,pink,pinkLite,pinkDark,chrome);
		AddWing(st, 1,pink,pinkLite,pinkDark,chrome);
		Box(st,V(-HW-0.25f,H+0.05f,-HD),V(-HW+0.05f,H+0.35f,HD),pinkDark,pink,pinkDark);
		Box(st,V( HW-0.05f,H+0.05f,-HD),V( HW+0.25f,H+0.35f,HD),pinkDark,pink,pinkDark);
		Box(st,V(-HW-0.1f,H,HD-0.25f),V(HW+0.1f,H+0.35f,HD+0.15f),pinkDark,pink,pinkDark);
	}

	private static void AddWing(SurfaceTool st,int side,Color pink,Color pinkLite,Color pinkDark,Color chrome)
	{
		float ox=side*(HW+0.15f), sx=side;
		Vector3 a=V(ox,H+0.1f,-HD-0.65f), b=V(ox+sx*1.4f,H+1.25f,-HD-0.55f), c=V(ox+sx*1.4f,H+1.65f,-HD-0.15f), d=V(ox,H+0.55f,-HD+0.15f);
		Vector3 a2=a+V(0,0,0.22f), b2=b+V(0,0,0.22f), c2p=c+V(0,0,0.22f), d2=d+V(0,0,0.22f);
		if (side>0){ Quad(st,a,b,c,d,pinkDark,pink,pinkLite,pink); Quad(st,b2,a2,d2,c2p,pinkDark,pinkDark,pink,pink); Quad(st,b,a,a2,b2,pink,pinkDark,pinkDark,pink); }
		else { Quad(st,b,a,d,c,pink,pinkDark,pink,pinkLite); Quad(st,a2,b2,c2p,d2,pinkDark,pinkDark,pink,pink); Quad(st,a,b,b2,a2,pinkDark,pink,pink,pinkDark); }
		Quad(st,b,b2,c2p,c,chrome,chrome,chrome,chrome);
		Box(st,V(ox+sx*1.25f-0.12f,H+1.25f,-HD-0.58f),V(ox+sx*1.25f+0.12f,H+1.62f,-HD-0.12f),pinkLite,new Color("fff0f7"),pink);
	}

	private static void AddBurger(SurfaceTool st)
	{
		Color bun=new("e6a45a"), bunDark=new("b86e35"), bunLite=new("f5c98a");
		Color patty=new("5a3324"), pattyLite=new("7a4a36");
		Color cheese=new("ffc94a"), cheeseDark=new("e6a820");
		Color lettuce=new("6fc45a"), lettuceDark=new("3f8f3a");
		Color tomato=new("e0524a"), tomatoDark=new("b83830"), sesame=new("fff3d6");
		Drum(st,V(0,6.0f,0), 2.1f,2.2f,0.65f,8,bunDark,bun,bunLite);
		Drum(st,V(0,6.65f,0),2.25f,2.25f,0.38f,8,patty,pattyLite,patty);
		Drum(st,V(0,7.03f,0),2.35f,2.35f,0.12f,8,cheeseDark,cheese,cheese);
		Drum(st,V(0,7.15f,0),2.05f,2.05f,0.18f,8,tomatoDark,tomato,tomato);
		Drum(st,V(0,7.33f,0),2.30f,2.20f,0.20f,8,lettuceDark,lettuce,lettuce);
		Dome(st,V(0,7.54f,0),2.15f,2.25f,8,bunDark,bun,bunLite); // top bun reaches ~9.79
		for(int i=0;i<6;i++){ float a=i*Mathf.Tau/6f; float y=8.2f+(i%3)*0.45f; float r=2.05f*(1f-(y-7.54f)/2.25f); Vector3 p=V(Mathf.Cos(a)*r,y,Mathf.Sin(a)*r); Quad(st,p+V(-0.07f,0,-0.10f),p+V(0.07f,0,-0.10f),p+V(0.07f,0.03f,0.10f),p+V(-0.07f,0.03f,0.10f),sesame,sesame,sesame,sesame); }
	}

	private static void AddCurvedDeck(SurfaceTool st,Color cream,Color pink,Color pinkLite,Color pinkDark,Color amber,Color amberHot)
	{
		const int seg = 6;
		const float y0 = 4.92f;
		float xr = HW - 0.2f, zBack = -HD - 0.03f, reach = 0.72f;
		float Y1(float s) => 5.04f + 0.36f * Mathf.Sin(Mathf.Pi * s);
		Vector3 backLow = V(0, y0, zBack), backTop = V(0, Y1(0.5f), zBack);
		for (int i = 0; i < seg; i++)
		{
			float s0 = (float)i / seg, s1 = (float)(i + 1) / seg;
			float x0 = Mathf.Lerp(-xr, xr, s0), x1 = Mathf.Lerp(-xr, xr, s1);
			float z0 = zBack - reach * Mathf.Sin(Mathf.Pi * s0), z1 = zBack - reach * Mathf.Sin(Mathf.Pi * s1);
			float t0 = Y1(s0), t1 = Y1(s1), m0 = (y0 + t0) * 0.5f, m1 = (y0 + t1) * 0.5f;
			// Arched streamline deck top + warm lit soffit.
			Tri(st, backTop, V(x0, t0, z0), V(x1, t1, z1), pinkLite, pinkLite, pink);
			Tri(st, backLow, V(x1, y0, z1), V(x0, y0, z0), amberHot, amberHot, amber);
			// Two-tone fascia keeps the Deco band readable at gameplay distance.
			Quad(st, V(x1, y0, z1), V(x0, y0, z0), V(x0, m0, z0), V(x1, m1, z1), pinkDark, pinkDark, pink, pink);
			Quad(st, V(x1, m1, z1), V(x0, m0, z0), V(x0, t0, z0), V(x1, t1, z1), pink, pink, cream, cream);
			if (i % 2 == 1)
			{
				float bx = (x0 + x1) * 0.5f, bz = (z0 + z1) * 0.5f - 0.02f, by = (m0 + m1) * 0.5f;
				Quad(st, V(bx + 0.07f, by - 0.05f, bz), V(bx - 0.07f, by - 0.05f, bz), V(bx - 0.07f, by + 0.05f, bz), V(bx + 0.07f, by + 0.05f, bz), amberHot, amberHot, amber, amber);
			}
		}
		// Centred Deco crest finishes the arch.
		Vector3 c = V(0, Y1(0.5f), zBack - reach + 0.02f);
		for (int i = 0; i < 6; i++)
		{
			float a0 = Mathf.Pi * i / 6f, a1 = Mathf.Pi * (i + 1) / 6f;
			Tri(st, c, c + V(Mathf.Cos(a1) * 0.34f, Mathf.Sin(a1) * 0.34f, 0), c + V(Mathf.Cos(a0) * 0.34f, Mathf.Sin(a0) * 0.34f, 0),
				cream, (i % 2 == 0) ? pink : pinkLite, (i % 2 == 0) ? pink : pinkLite);
		}
	}

	private static void AddBrandBurst(SurfaceTool st,Color ink,Color pink,Color pinkLite)
	{
		const int rays = 12;
		Vector3 c = V(0, 6.85f, 2.6f);
		const float r = 2.90f;
		for (int i = 0; i < rays; i++)
		{
			float a0 = Mathf.Tau * i / rays, a1 = Mathf.Tau * (i + 1) / rays;
			bool hot = i % 2 == 0;
			Tri(st, c, c + V(Mathf.Cos(a1) * r, Mathf.Sin(a1) * r, 0), c + V(Mathf.Cos(a0) * r, Mathf.Sin(a0) * r, 0),
				ink, hot ? pink : ink.Lightened(0.12f), hot ? pinkLite : ink.Lightened(0.12f));
		}
	}

	private static void Drum(SurfaceTool st,Vector3 c,float r0,float r1,float h,int sides,Color dark,Color mid,Color lite)
	{
		for(int i=0;i<sides;i++)
		{
			float a0=i*Mathf.Tau/sides, a1=(i+1)*Mathf.Tau/sides;
			Vector3 p0=new(c.X+Mathf.Cos(a0)*r0,c.Y,c.Z+Mathf.Sin(a0)*r0);
			Vector3 p1=new(c.X+Mathf.Cos(a1)*r0,c.Y,c.Z+Mathf.Sin(a1)*r0);
			Vector3 p2=new(c.X+Mathf.Cos(a1)*r1,c.Y+h,c.Z+Mathf.Sin(a1)*r1);
			Vector3 p3=new(c.X+Mathf.Cos(a0)*r1,c.Y+h,c.Z+Mathf.Sin(a0)*r1);
			Color s0=(i%2==0)?mid:dark;
			Quad(st,p0,p1,p2,p3,s0,s0,lite,lite);
			Vector3 top=new(c.X,c.Y+h,c.Z);
			Tri(st,top,p3,p2,lite,lite,(i%2==0)?mid:lite);
		}
	}
	private static void Dome(SurfaceTool st,Vector3 c,float r,float h,int sides,Color dark,Color mid,Color lite)
	{
		for(int i=0;i<sides;i++)
		{
			float a0=i*Mathf.Tau/sides, a1=(i+1)*Mathf.Tau/sides;
			Vector3 p0=new(c.X+Mathf.Cos(a0)*r,c.Y,c.Z+Mathf.Sin(a0)*r);
			Vector3 p1=new(c.X+Mathf.Cos(a1)*r,c.Y,c.Z+Mathf.Sin(a1)*r);
			Vector3 tip=new(c.X,c.Y+h,c.Z);
			Color s0=(i%2==0)?mid:dark;
			Tri(st,p0,p1,tip,s0,s0,lite);
		}
	}
	private static void AddRooflineAccent(SurfaceTool st,Color pink,Color pinkLite,Color pinkDark,Color chrome,Color chromeDark)
	{
		// Stepped roofline/parapet reinforcement (stays within existing footprint).
		Box(st,V(-HW-0.2f,H,-HD-0.2f),V(HW+0.2f,H+0.25f,HD+0.2f),pinkDark,pink,pinkDark);
		Box(st,V(-HW-0.25f,H+0.25f,-HD-0.25f),V(HW+0.25f,H+0.40f,HD+0.25f),chromeDark,chrome,chromeDark);
		Box(st,V(-HW-0.15f,H+0.40f,-HD-0.15f),V(HW+0.15f,H+0.55f,HD-0.15f),pink,pinkLite,pinkDark);
	}

	private static void AddEntranceFrame(SurfaceTool st,Color door,Color doorDark,Color chrome,Color trim,Color glass,Color glassDark,Color pink,Color pinkLite,Color pinkDark)
	{
		// Pilasters and a warm transom band around the recessed entry.
		Box(st,V(-1.35f,0,-HD-0.12f),V(-1.15f,3.35f,-HD+0.05f),chromeDark,chrome,chromeDark);
		Box(st,V(1.15f,0,-HD-0.12f),V(1.35f,3.35f,-HD+0.05f),chromeDark,chrome,chromeDark);
		Quad(st,V(-1.15f,3.25f,-HD-0.04f),V(1.15f,3.25f,-HD-0.04f),V(1.15f,3.75f,-HD-0.04f),V(-1.15f,3.75f,-HD-0.04f),glassDark,glassDark,glass,glass);
		Frame(st,-1.2f,3.2f,1.2f,3.8f,-HD-0.05f,0.08f,chrome,chromeDark);
		// Small marquee blade under the cornice.
		Box(st,V(-1.6f,3.85f,-HD-0.62f),V(1.6f,4.05f,-HD+0.12f),pink,pinkLite,pinkDark);
	}

	private static void AddLobbyWarmth(SurfaceTool st,Color door,Color doorDark,Color glass,Color glassDark,Color amber,Color amberHot)
	{
		// Warm interior spill at ground and door glass.
		HStrip(st,-1.1f,1.1f,0.02f,0.22f,-HD-0.06f,amber,amberHot);
		Quad(st,V(-1.05f,0.15f,-HD+0.02f),V(1.05f,0.15f,-HD+0.02f),V(1.05f,3.05f,-HD+0.02f),V(-1.05f,3.05f,-HD+0.02f),glassDark,glassDark,glass,glass);
	}

	private static void AddSunshadeLayers(SurfaceTool st,Color glass,Color glassDark,Color chrome,Color trim,Color awning,Color awningDark)
	{
		// Eyebrow sunshades above booth windows.
		foreach (float cx in new float[] { -3.6f, 3.6f })
		{
			Box(st,V(cx-1.35f,4.15f,-HD-0.24f),V(cx+1.35f,4.30f,-HD+0.06f),chrome,trim,chromeDark);
			Quad(st,V(cx-1.35f,4.05f,-HD-0.26f),V(cx+1.35f,4.05f,-HD-0.26f),V(cx+1.35f,4.15f,-HD-0.26f),V(cx-1.35f,4.15f,-HD-0.26f),awning,awning,awningDark,awningDark);
		}
	}

	private static void Box(SurfaceTool st,Vector3 mn,Vector3 mx,Color side,Color top,Color front)
	{
		Vector3 a=new(mn.X,mn.Y,mn.Z), b=new(mx.X,mn.Y,mn.Z), c2=new(mx.X,mx.Y,mn.Z), d=new(mn.X,mx.Y,mn.Z);
		Vector3 e=new(mn.X,mn.Y,mx.Z), f=new(mx.X,mn.Y,mx.Z), g=new(mx.X,mx.Y,mx.Z), h2=new(mn.X,mx.Y,mx.Z);
		Quad(st,a,b,c2,d,front,front,front,front); Quad(st,f,e,h2,g,front,front,front,front);
		Quad(st,e,a,d,h2,side,side,side,side); Quad(st,b,f,g,c2,side,side,side,side);
		Quad(st,d,c2,g,h2,top,top,top,top); Quad(st,e,f,b,a,side,side,side,side);
	}
	private static void HStrip(SurfaceTool st,float x0,float x1,float y0,float y1,float z,Color a,Color b)
		=> Quad(st,V(x0,y0,z),V(x1,y0,z),V(x1,y1,z),V(x0,y1,z),a,a,b,b);
	private static void VSideStrip(SurfaceTool st,float x,float y0,float y1,float z0,float z1,int side,Color dark,Color lite)
	{ if (side>0) Quad(st,V(x,y0,z0),V(x,y0,z1),V(x,y1,z1),V(x,y1,z0),dark,dark,lite,lite); else Quad(st,V(x,y0,z1),V(x,y0,z0),V(x,y1,z0),V(x,y1,z1),dark,dark,lite,lite); }
	private static void Frame(SurfaceTool st,float x0,float y0,float x1,float y1,float z,float t,Color c1,Color c2)
	{ HStrip(st,x0,x1,y1-t,y1,z,c2,c2); HStrip(st,x0,x0+t,y0,y1-t,z,c1,c2); HStrip(st,x1-t,x1,y0,y1-t,z,c2,c1); }
	private static void FrameBack(SurfaceTool st,float x0,float y0,float x1,float y1,float z,float t,Color c)
	{ HStrip(st,x1,x0,y1-t,y1,z,c,c); HStrip(st,x0+t,x0,y0,y1-t,z,c,c); HStrip(st,x1,x1-t,y0,y1-t,z,c,c); }
	private static void Tri(SurfaceTool st,Vector3 a,Vector3 b,Vector3 c,Color ca,Color cb,Color cc)
	{ st.SetColor(Tint(ca,a)); st.AddVertex(a); st.SetColor(Tint(cb,b)); st.AddVertex(b); st.SetColor(Tint(cc,c)); st.AddVertex(c); }
	private static void Quad(SurfaceTool st,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color ca,Color cb,Color cc,Color cd)
	{ Tri(st,a,b,c,ca,cb,cc); Tri(st,a,c,d,ca,cc,cd); }
	private static Color Tint(Color c,Vector3 p)
	{
		float ao = 0.72f + Mathf.Clamp(p.Y * 0.035f, 0f, 0.28f);
		float sun = 0.96f + Mathf.Clamp(p.X * 0.01f, -0.05f, 0.06f) - Mathf.Clamp(p.Z * 0.008f, -0.04f, 0.04f);
		return new Color(Mathf.Clamp(c.R*ao*sun,0,1), Mathf.Clamp(c.G*ao*(sun*0.98f+0.01f),0,1), Mathf.Clamp(c.B*ao*(1.02f - (sun-1f)*0.3f),0,1), c.A);
	}
}
