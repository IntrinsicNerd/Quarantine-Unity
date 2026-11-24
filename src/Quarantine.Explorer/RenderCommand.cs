using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Numerics;
using Quarantine.Formats;

namespace Quarantine.Explorer;

/// <summary>Headless renders for comparing against screenshots of the original game.</summary>
static class RenderCommand
{
    public const string Usage =
        "--render <STEM> <engineX> <engineY> <engineZ> <headingDeg> <pitchDeg> <width> <height> <out.png> [--fov deg] [--eye-height units]\n" +
        "    heading: engine degrees (0 = south, 90 = east). pitch: + looks up. With --eye-height, engineZ is ignored and the camera\n" +
        "    sits that far above the lowest floor under (X, Y).\n" +
        "--render-spawn <out.png>\n" +
        "    KCITY new-game spawn at cab eye height, 64° FOV, rendered at 320×200 and upscaled (nearest) to 1600×1200 (4:3, like DOSBox).";

    public static int Run(string[] args)
    {
        try
        {
            var g = DataFolder.TryAuto(out var error) ?? throw new InvalidOperationException("no data folder: " + error);
            if (args[0] == "--render-spawn")
            {
                if (args.Length < 2) throw new ArgumentException("missing out.png");
                var gpu = DistrictGpu.Get(g, Textures.ForStem("KCITY")!);
                using var small = gpu.Render(gpu.WholeDistrict, gpu.SpawnCamera(), new RenderOptions(), 320, 200);
                Save(Scale(small, 1600, 1200), args[1]);
                Console.WriteLine($"spawn camera {gpu.SpawnCamera()} fov {Camera.GameFovDeg:0.0}° -> {args[1]}");
                return 0;
            }
            if (args.Length < 10) throw new ArgumentException("not enough arguments");
            var d = Textures.ForStem(args[1]) ?? throw new ArgumentException($"unknown district {args[1]}");
            float F(int i) => float.Parse(args[i], CultureInfo.InvariantCulture);
            var cam = new Camera { Pos = new Vector3(F(2), F(3), F(4)), Heading = F(5) * MathF.PI / 180, Pitch = F(6) * MathF.PI / 180 };
            int w = int.Parse(args[7]), h = int.Parse(args[8]);
            var dg = DistrictGpu.Get(g, d);
            for (int i = 10; i + 1 < args.Length; i += 2)
            {
                if (args[i] == "--fov") cam.HFovDeg = F(i + 1);
                else if (args[i] == "--eye-height") cam.Pos.Z = dg.SupportZ(cam.Pos.X, cam.Pos.Y) - F(i + 1);
                else throw new ArgumentException($"unknown option {args[i]}");
            }
            Save(dg.Render(dg.WholeDistrict, cam, new RenderOptions(), w, h), args[9]);
            Console.WriteLine($"{d.Stem} camera {cam} fov {cam.HFovDeg:0.0}° -> {args[9]}");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            Console.Error.WriteLine(Usage);
            return 2;
        }
    }

    public static Bitmap Scale(Bitmap b, int w, int h)
    {
        var r = new Bitmap(w, h);
        using var gr = Graphics.FromImage(r);
        gr.InterpolationMode = InterpolationMode.NearestNeighbor;
        gr.PixelOffsetMode = PixelOffsetMode.Half;
        gr.DrawImage(b, 0, 0, w, h);
        return r;
    }

    public static void Save(Bitmap b, string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (dir != null) Directory.CreateDirectory(dir);
        b.Save(path, ImageFormat.Png);
        b.Dispose();
    }
}
