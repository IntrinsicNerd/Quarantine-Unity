using Buffer = System.Buffer;
using PixelFormat = OpenTK.Graphics.OpenGL4.PixelFormat;
using BmpFormat = System.Drawing.Imaging.PixelFormat;
using ImageLockMode = System.Drawing.Imaging.ImageLockMode;
using System.Numerics;
using System.Runtime.InteropServices;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Windowing.Common;
using NativeWindow = OpenTK.Windowing.Desktop.NativeWindow;
using NativeWindowSettings = OpenTK.Windowing.Desktop.NativeWindowSettings;
using Quarantine.Formats;

namespace Quarantine.Explorer;

/// <summary>A camera in engine space (X east, Y south, Z down). Heading/pitch in radians.</summary>
sealed class Camera
{
    public Vector3 Pos;
    /// <summary>Engine heading: 0 = south, π/2 = east (forward = (sin h, cos h)), as DistrictLayout.HeadingForward.</summary>
    public float Heading;
    /// <summary>Positive looks up (towards −Z).</summary>
    public float Pitch;
    public float HFovDeg = GameFovDeg;
    /// <summary>When &gt; 0: orthographic straight down, this many world units across the image.</summary>
    public float OrthoWidth;

    // DOS projection 0x30DC8: screenX = 160 + 256*side/depth (reference/seabrook-quarantine/README.md "VGA renderer",
    // Qwebgpu/cab-view.js header). Half-width 160 over focal length 256 gives 2*atan(160/256) ≈ 64.0° horizontal.
    public static readonly float GameFovDeg = (float)(2 * Math.Atan(160.0 / 256.0) * 180 / Math.PI);
    // The DOS eye is the cab origin itself (driving.js cameraPose adds taxiEye only for the HD model), and the cab origin
    // sits DistrictLayout.CabRideHeight = 20 units above the supporting floor (SKIPIT 0x31AF7, cab-dimensions.js:2).
    public const float GameEyeHeight = DistrictLayout.CabRideHeight;

    public Vector3 Forward => new(MathF.Cos(Pitch) * MathF.Sin(Heading), MathF.Cos(Pitch) * MathF.Cos(Heading), -MathF.Sin(Pitch));
    /// <summary>Horizontal screen-right: (−forward.y, forward.x), as cab-view.js:92.</summary>
    public Vector3 Right => new(-MathF.Cos(Heading), MathF.Sin(Heading), 0);

    public Matrix4x4 ViewProj(int w, int h)
    {
        float aspect = w / (float)h;
        if (OrthoWidth > 0)
        {
            // Looking straight down with north at the top of the image, like the map pane.
            var v = Matrix4x4.CreateLookAt(Pos, Pos + new Vector3(0, 0, 1), new Vector3(0, -1, 0));
            return v * Matrix4x4.CreateOrthographic(OrthoWidth, OrthoWidth / aspect, 1, 100000);
        }
        // Up is −Z. Engine space is right-handed, so a right-handed look-at keeps the city unmirrored.
        var view = Matrix4x4.CreateLookAt(Pos, Pos + Forward, Vector3.Cross(Right, Forward));
        float vfov = 2 * MathF.Atan(MathF.Tan(HFovDeg * MathF.PI / 360) / aspect);
        return view * Matrix4x4.CreatePerspectiveFieldOfView(vfov, aspect, 4, 400000);
    }

    public override string ToString() =>
        $"{Pos.X:0} {Pos.Y:0} {Pos.Z:0} heading {Heading * 180 / MathF.PI:0.#}° pitch {Pitch * 180 / MathF.PI:0.#}°";
}

sealed class RenderOptions
{
    public bool Wireframe, Normals, Labels, Fog, ClassColours;
    public bool Floors = true, Walls = true, Placements = true;
    public Color Sky = Color.FromArgb(24, 14, 34);
}

/// <summary>Triangles of one view (a block, 3×3 cells, or a whole district) uploaded to the GPU.</summary>
sealed class Scene
{
    public int Vao, Vbo, NormalVao, NormalVbo, NormalCount;
    public int FloorCount, WallCount, PlacementCount; // vertices, stored in that order
    public readonly List<(Vector3 At, string Text)> Labels = new();
    public Vector3 Min = new(float.MaxValue), Max = new(float.MinValue);
    public Vector3 Centre => (Min + Max) / 2;
}

/// <summary>
/// OpenGL 3.3 core renderer. Everything is drawn into an off-screen framebuffer and read back into a Bitmap, so the GUI,
/// the --render command line and the self-test all share one code path, and labels can be drawn on top with GDI.
/// The context lives in a hidden GLFW window (OpenTK NativeWindow) on the UI thread.
/// </summary>
sealed class DistrictGpu
{
    const int Floats = 12; // pos3, uv2, layer + uv scale (3), flags, shade, billboard offset, class

    static NativeWindow? window;
    static int program, fbo, colorRb, depthRb, fboW, fboH;
    static readonly Dictionary<string, DistrictGpu> cache = new();

    public readonly DistrictInfo District;
    public readonly DistrictMesh Mesh;
    public readonly ObjClassDat? Classes;
    readonly int texture;
    readonly Dictionary<(int Bank, int Image), (int Layer, float Sx, float Sy)> layers = new();
    Scene? whole;

    public static DistrictGpu Get(GameData g, DistrictInfo d)
    {
        MakeCurrent();
        string key = g.Root + "|" + d.Stem;
        if (!cache.TryGetValue(key, out var dg)) cache[key] = dg = new DistrictGpu(g, d);
        return dg;
    }

    static void MakeCurrent()
    {
        if (window == null)
        {
            window = new NativeWindow(new NativeWindowSettings
            {
                StartVisible = false, ClientSize = new OpenTK.Mathematics.Vector2i(64, 64), Title = "Quarantine GL",
                APIVersion = new Version(3, 3), Profile = ContextProfile.Core, Flags = ContextFlags.ForwardCompatible,
            });
            window.MakeCurrent();
            program = BuildProgram();
        }
        window.MakeCurrent();
    }

    DistrictGpu(GameData g, DistrictInfo d)
    {
        District = d;
        Mesh = DistrictMesh.Load(g, d);
        string obj = $"OBJ{d.Index}.DAT";
        Classes = g.Has(obj) ? ObjClassDat.Load(g.PathOf(obj)) : null;

        // One texture-array layer per image: floor tiles 0–14 first, then every frame of every bank.
        // Layers are as big as the largest frame; smaller frames sit top-left and the shader scales UVs by (Sx, Sy).
        var rgba = g.GetPalette(d).ToRgba32(index0Transparent: true);
        var floor = g.GetImg(d.FloorImg);
        var images = new List<(int Bank, int Image, int W, int H, byte[] Px)>();
        for (int t = 0; t < 15; t++)
        {
            var px = new byte[64 * 64];
            for (int row = 0; row < 64; row++)
                Buffer.BlockCopy(floor.Indices, (t / 5 * 64 + row) * floor.ImageWidth + t % 5 * 64, px, row * 64, 64);
            images.Add((-1, t, 64, 64, px));
        }
        for (int b = 0; b < d.Banks.Length; b++)
        {
            if (!g.Has(d.Banks[b])) continue;
            var spr = g.GetSprite(d.Banks[b]);
            for (int i = 0; i < spr.Frames.Count; i++)
                if (spr.Frames[i].Width > 0 && spr.Frames[i].Height > 0)
                    images.Add((b, i, spr.Frames[i].Width, spr.Frames[i].Height, spr.Frames[i].Pixels));
        }
        int lw = images.Max(x => x.W), lh = images.Max(x => x.H);
        texture = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2DArray, texture);
        GL.TexImage3D(TextureTarget.Texture2DArray, 0, PixelInternalFormat.Rgba8, lw, lh, images.Count, 0, PixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
        for (int l = 0; l < images.Count; l++)
        {
            var (bank, image, w, h, px) = images[l];
            var buf = new byte[w * h * 4];
            for (int i = 0; i < px.Length; i++) Buffer.BlockCopy(rgba, px[i] * 4, buf, i * 4, 4);
            GL.TexSubImage3D(TextureTarget.Texture2DArray, 0, 0, 0, l, w, h, 1, PixelFormat.Rgba, PixelType.UnsignedByte, buf);
            layers[(bank, image)] = (l, w / (float)lw, h / (float)lh);
        }
        // Nearest filtering keeps the original pixel look; wrapping is done in the shader with fract().
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
    }

    /// <summary>OBJ%d.DAT contact class of a placement face, or −1. PCITY has one row per POBJECT bank, others one row.</summary>
    public int ContactClass(MeshFace f)
    {
        if (Classes == null || f.Kind != FaceKind.Placement) return -1;
        int row = District.Index == 2 ? f.Bank - 6 : 0;
        return row >= 0 && row < Classes.Rows.Count && f.Image < Classes.Rows[row].Length ? Classes.Rows[row][f.Image] : -1;
    }

    public Scene WholeDistrict => whole ??= BuildScene(Mesh.BuildDistrict(), labels: false);

    public Scene BuildScene(List<MeshFace> faces, bool labels)
    {
        MakeCurrent();
        var s = new Scene();
        var data = new List<float>();
        var normals = new List<float>();
        foreach (var kind in new[] { FaceKind.Floor, FaceKind.Wall, FaceKind.Placement })
        {
            int before = data.Count;
            foreach (var f in faces.Where(f => f.Kind == kind))
            {
                foreach (var v in f.Vertices) { s.Min = Vector3.Min(s.Min, v); s.Max = Vector3.Max(s.Max, v); }
                var c = f.Kind == FaceKind.Placement ? f.Center : f.Vertices.Aggregate(Vector3.Zero, (a, v) => a + v) / f.Vertices.Length;
                if (labels) s.Labels.Add((c, f.Kind == FaceKind.Floor ? $"F{f.Image}" : $"{f.Bank}:{f.Image}"));
                if (f.Kind == FaceKind.Placement) AddBillboard(data, f);
                else
                {
                    AddPolygon(data, f);
                    if (f.DoubleSided) AddPolygon(data, f.BackFace());
                    var tip = c + f.Normal * 24;
                    normals.AddRange(new[] { c.X, c.Y, c.Z }.Concat(new float[9]));
                    normals.AddRange(new[] { tip.X, tip.Y, tip.Z }.Concat(new float[9]));
                }
            }
            int n = (data.Count - before) / Floats;
            if (kind == FaceKind.Floor) s.FloorCount = n; else if (kind == FaceKind.Wall) s.WallCount = n; else s.PlacementCount = n;
        }
        (s.Vao, s.Vbo) = Upload(data);
        (s.NormalVao, s.NormalVbo) = Upload(normals);
        s.NormalCount = normals.Count / Floats;
        return s;

        void AddPolygon(List<float> o, MeshFace f)
        {
            float shade = f.Kind == FaceKind.Floor ? (f.Ceiling ? 0.7f : 1f) : 0.65f + 0.35f * MathF.Abs(f.Normal.X);
            // Fan [0, k−1, k] as the JS; with engine winding (cross along Normal) this is counter-clockwise from the front.
            for (int k = 2; k < f.Vertices.Length; k++)
                foreach (int i in new[] { 0, k - 1, k }) Vertex(o, f, f.Vertices[i], f.Uvs[i], shade, 0);
        }

        void AddBillboard(List<float> o, MeshFace f)
        {
            // Vertices are the centre column; the vertex shader pushes them sideways along the camera's right vector.
            var top = f.Center + new Vector3(0, 0, -f.Height / 2);
            var bottom = f.Center + new Vector3(0, 0, f.Height / 2);
            float hw = f.Width / 2;
            var q = new (Vector3 P, Vector2 Uv, float Side)[]
            {
                (top, new(0, 0), -hw), (bottom, new(0, 1), -hw), (bottom, new(1, 1), hw), (top, new(1, 0), hw),
            };
            foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) Vertex(o, f, q[i].P, q[i].Uv, 1, q[i].Side);
        }

        void Vertex(List<float> o, MeshFace f, Vector3 p, Vector2 uv, float shade, float side)
        {
            bool found = layers.TryGetValue((f.Kind == FaceKind.Floor ? -1 : f.Bank, f.Image), out var l);
            int flags = (f.Transparent ? 1 : 0) | (f.Resolved && found ? 0 : 2);
            o.AddRange(new[] { p.X, p.Y, p.Z, uv.X, uv.Y, l.Layer, l.Sx, l.Sy, flags, shade, side, ContactClass(f) });
        }
    }

    static (int Vao, int Vbo) Upload(List<float> data)
    {
        int vao = GL.GenVertexArray(), vbo = GL.GenBuffer();
        GL.BindVertexArray(vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, vbo);
        var arr = data.ToArray();
        GL.BufferData(BufferTarget.ArrayBuffer, arr.Length * sizeof(float), arr, BufferUsageHint.StaticDraw);
        int stride = Floats * sizeof(float);
        GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, 0);
        GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, 3 * sizeof(float));
        GL.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, stride, 5 * sizeof(float));
        GL.VertexAttribPointer(3, 4, VertexAttribPointerType.Float, false, stride, 8 * sizeof(float));
        for (int i = 0; i < 4; i++) GL.EnableVertexAttribArray(i);
        return (vao, vbo);
    }

    public static void Delete(Scene s)
    {
        MakeCurrent();
        GL.DeleteVertexArray(s.Vao); GL.DeleteBuffer(s.Vbo);
        GL.DeleteVertexArray(s.NormalVao); GL.DeleteBuffer(s.NormalVbo);
    }

    // OBJ%d.DAT legend: 0 none, 1 weak jump, 2 jump, 3 big jump, 4 subtle slide, 5 slide, 6 big slide,
    // 7 stop no bounce, 8 stop & bounce, 9 tree.
    public static readonly Color[] ClassColours =
    {
        Color.Gray, Color.LightGreen, Color.Lime, Color.DarkGreen, Color.LightSkyBlue, Color.DodgerBlue, Color.Navy,
        Color.Orange, Color.Red, Color.SaddleBrown,
    };

    public Bitmap Render(Scene s, Camera cam, RenderOptions o, int w, int h)
    {
        MakeCurrent();
        if (w != fboW || h != fboH) ResizeFbo(w, h);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
        GL.Viewport(0, 0, w, h);
        GL.ClearColor(o.Sky.R / 255f, o.Sky.G / 255f, o.Sky.B / 255f, 1);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        GL.Enable(EnableCap.DepthTest);
        GL.UseProgram(program);
        var vp = cam.ViewProj(w, h);
        GL.UniformMatrix4(GL.GetUniformLocation(program, "uMvp"), 1, false, ref vp.M11);
        var right = cam.OrthoWidth > 0 ? Vector3.UnitX : cam.Right;
        GL.Uniform2(GL.GetUniformLocation(program, "uRight"), right.X, right.Y);
        GL.Uniform4(GL.GetUniformLocation(program, "uFog"), o.Sky.R / 255f, o.Sky.G / 255f, o.Sky.B / 255f, o.Fog ? 6000f : 0f);
        GL.Uniform1(GL.GetUniformLocation(program, "uShowClass"), o.ClassColours ? 1 : 0);
        for (int i = 0; i < ClassColours.Length; i++)
            GL.Uniform3(GL.GetUniformLocation(program, $"uClassColours[{i}]"), ClassColours[i].R / 255f, ClassColours[i].G / 255f, ClassColours[i].B / 255f);
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(TextureTarget.Texture2DArray, texture);
        GL.Uniform1(GL.GetUniformLocation(program, "uAtlas"), 0);
        int solid = GL.GetUniformLocation(program, "uSolid");
        GL.Uniform4(solid, 0.3f, 1f, 0.4f, o.Wireframe ? 1f : 0f);

        // Back faces are culled so that a wall facing the wrong way shows up as a hole instead of hiding the problem.
        GL.Enable(EnableCap.CullFace);
        GL.FrontFace(FrontFaceDirection.Ccw);
        GL.PolygonMode(TriangleFace.FrontAndBack, o.Wireframe ? PolygonMode.Line : PolygonMode.Fill);
        GL.BindVertexArray(s.Vao);
        if (o.Floors) GL.DrawArrays(PrimitiveType.Triangles, 0, s.FloorCount);
        if (o.Walls) GL.DrawArrays(PrimitiveType.Triangles, s.FloorCount, s.WallCount);
        GL.Disable(EnableCap.CullFace);
        if (o.Placements) GL.DrawArrays(PrimitiveType.Triangles, s.FloorCount + s.WallCount, s.PlacementCount);
        GL.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Fill);
        if (o.Normals)
        {
            GL.Uniform4(solid, 1f, 1f, 0f, 1f);
            GL.BindVertexArray(s.NormalVao);
            GL.DrawArrays(PrimitiveType.Lines, 0, s.NormalCount);
        }

        var bmp = new Bitmap(w, h, BmpFormat.Format32bppArgb);
        var bits = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, BmpFormat.Format32bppArgb);
        var row = new byte[w * 4];
        var all = new byte[w * h * 4];
        GL.ReadPixels(0, 0, w, h, PixelFormat.Bgra, PixelType.UnsignedByte, all);
        for (int y = 0; y < h; y++) // GL rows are bottom-up
        {
            Buffer.BlockCopy(all, (h - 1 - y) * w * 4, row, 0, row.Length);
            for (int x = 3; x < row.Length; x += 4) row[x] = 255;
            Marshal.Copy(row, 0, bits.Scan0 + y * bits.Stride, row.Length);
        }
        bmp.UnlockBits(bits);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);

        if (o.Labels && s.Labels.Count > 0)
        {
            using var gr = Graphics.FromImage(bmp);
            using var font = new Font("Consolas", 8f);
            foreach (var (at, text) in s.Labels)
            {
                var c = Vector4.Transform(new Vector4(at, 1), vp);
                if (c.W <= 0) continue;
                float x = (c.X / c.W + 1) / 2 * w, y = (1 - c.Y / c.W) / 2 * h;
                gr.DrawString(text, font, Brushes.Black, x + 1, y + 1);
                gr.DrawString(text, font, Brushes.White, x, y);
            }
        }
        return bmp;
    }

    static void ResizeFbo(int w, int h)
    {
        if (fbo == 0) { fbo = GL.GenFramebuffer(); colorRb = GL.GenRenderbuffer(); depthRb = GL.GenRenderbuffer(); }
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, colorRb);
        GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.Rgba8, w, h);
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, colorRb);
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, depthRb);
        GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.DepthComponent24, w, h);
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, depthRb);
        var status = GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        if (status != FramebufferErrorCode.FramebufferComplete) throw new InvalidOperationException("framebuffer: " + status);
        fboW = w; fboH = h;
    }

    static int BuildProgram()
    {
        const string vs = """
            #version 330 core
            layout(location = 0) in vec3 aPos;
            layout(location = 1) in vec2 aUv;
            layout(location = 2) in vec3 aTex;   // layer, u scale, v scale
            layout(location = 3) in vec4 aMisc;  // flags, shade, billboard side offset, contact class
            uniform mat4 uMvp;
            uniform vec2 uRight;
            out vec2 vUv; flat out vec3 vTex; flat out int vFlags; out float vShade; flat out int vClass; out float vDepth;
            void main() {
                vec3 p = aPos;
                p.xy += uRight * aMisc.z;
                gl_Position = uMvp * vec4(p, 1.0);
                vUv = aUv; vTex = aTex; vFlags = int(aMisc.x + 0.5); vShade = aMisc.y; vClass = int(round(aMisc.w));
                vDepth = gl_Position.w;
            }
            """;
        const string fs = """
            #version 330 core
            in vec2 vUv; flat in vec3 vTex; flat in int vFlags; in float vShade; flat in int vClass; in float vDepth;
            uniform sampler2DArray uAtlas;
            uniform vec4 uSolid;      // a > 0: draw this flat colour (wireframe, normals)
            uniform vec4 uFog;        // rgb, distance (0 = off)
            uniform int uShowClass;
            uniform vec3 uClassColours[10];
            out vec4 color;
            void main() {
                if (uSolid.a > 0.0) { color = uSolid; return; }
                if ((vFlags & 2) != 0) { color = vec4(1.0, 0.0, 1.0, 1.0); return; } // unresolved material
                vec4 c = texture(uAtlas, vec3(fract(vUv) * vTex.yz, vTex.x));
                if ((vFlags & 1) != 0 && c.a < 0.5) discard; // palette index 0 is see-through
                vec3 rgb = c.rgb * vShade;
                if (uShowClass == 1 && vClass >= 0 && vClass < 10) rgb = mix(rgb, uClassColours[vClass], 0.65);
                if (uFog.w > 0.0) rgb = mix(rgb, uFog.rgb, clamp(vDepth / uFog.w, 0.0, 1.0));
                color = vec4(rgb, 1.0);
            }
            """;
        int Compile(ShaderType t, string src)
        {
            int sh = GL.CreateShader(t);
            GL.ShaderSource(sh, src);
            GL.CompileShader(sh);
            GL.GetShader(sh, ShaderParameter.CompileStatus, out int ok);
            if (ok == 0) throw new InvalidOperationException($"{t}: {GL.GetShaderInfoLog(sh)}");
            return sh;
        }
        int p = GL.CreateProgram();
        GL.AttachShader(p, Compile(ShaderType.VertexShader, vs));
        GL.AttachShader(p, Compile(ShaderType.FragmentShader, fs));
        GL.LinkProgram(p);
        GL.GetProgram(p, GetProgramParameterName.LinkStatus, out int linked);
        if (linked == 0) throw new InvalidOperationException("link: " + GL.GetProgramInfoLog(p));
        return p;
    }

    /// <summary>Z of the lowest upward-facing floor of the cell containing (x, y), or 0 when none.
    /// shortcut: picks the lowest floor, so under a bridge you get the street; take a hint height if bridges matter.</summary>
    public float SupportZ(float x, float y)
    {
        int cx = (int)Math.Floor(x / DistrictLayout.CellSize), cy = (int)Math.Floor(y / DistrictLayout.CellSize);
        if (cx < 0 || cy < 0 || cx >= Mesh.Map.Width || cy >= Mesh.Map.Height) return 0;
        float best = float.NaN;
        foreach (var f in Mesh.BuildCell(cx, cy))
            if (f.Kind == FaceKind.Floor && !f.Ceiling && Inside(f.Vertices, x, y) && !(f.Vertices[0].Z <= best))
                best = f.Vertices[0].Z;
        return float.IsNaN(best) ? 0 : best;
    }

    static bool Inside(Vector3[] v, float x, float y)
    {
        bool inside = false;
        for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
            if ((v[i].Y > y) != (v[j].Y > y) && x <= (v[j].X - v[i].X) * (y - v[i].Y) / (v[j].Y - v[i].Y) + v[i].X) inside = !inside;
        return inside;
    }

    /// <summary>The new-game camera: KCITY spawn, cab eye height, game FOV, level, facing the spawn heading.</summary>
    public Camera SpawnCamera(float eyeHeight = Camera.GameEyeHeight, float fov = 0)
    {
        var sp = DistrictLayout.NewGameSpawn;
        return new Camera
        {
            Pos = new Vector3(sp.Position.X, sp.Position.Y, SupportZ(sp.Position.X, sp.Position.Y) - eyeHeight),
            Heading = sp.HeadingDegrees * MathF.PI / 180,
            HFovDeg = fov > 0 ? fov : Camera.GameFovDeg,
        };
    }
}
