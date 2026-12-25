param([Parameter(Mandatory)][string]$Source,
      [string]$Output)
if (!$Output) { $Output = Join-Path $PSScriptRoot '../src/DiabloDefenceRemastered/OwnAssets/monsters' }
$ErrorActionPreference = 'Stop'
Add-Type -ReferencedAssemblies System.Drawing,System.Web.Extensions -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Web.Script.Serialization;

public static class CadencePack
{
    public class Sheet
    {
        public string name;
        public int start, count;
        public double sx, sy;
        public double[] rowY;
        public float[] gain;
        public int[][] rects; // left, top, right, bottom, pivotX, pivotY in source pixels
    }

    // Match OssuaryPose.ApplyCadence. Each pose has five authored directions and three reflections.
    static void Put(Bitmap cell, Graphics page, int pose, int dir)
    {
        int slot = (pose < 31 ? pose : pose - 31) * 8 + dir;
        page.DrawImageUnscaled(cell, slot % 16 * cell.Width, slot / 16 * cell.Height);
    }

    static void Pack(Sheet s, int first, Bitmap src, Graphics g, ImageAttributes color)
    {
        if (s.rects.Length != s.count * 5) throw new InvalidDataException(s.name);
        for (int d=0; d<5; ++d)
        for (int j=0; j<s.count; ++j)
        {
            int pose = first + j;
            double sy = s.sy * s.rowY[d];
            int[] a = s.rects[d*s.count+j];
            int w = pose < 31 ? 256 : 192;
            int h = pose < 31 ? 224 : 200;
            var rect = Rectangle.FromLTRB(a[0],a[1],a[2],a[3]);
            int x = (int)Math.Round(w/2+(a[0]-a[4])*s.sx);
            int y = (int)Math.Round(h-(pose < 31 ? 28 : 16)+(a[1]-a[5])*sy);
            using (var crop = src.Clone(rect,PixelFormat.Format32bppArgb))
            using (var cell = new Bitmap(w,h))
            {
                using (var p = Graphics.FromImage(cell))
                {
                    p.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    p.PixelOffsetMode = PixelOffsetMode.Half;
                    var dest = new Rectangle(x,y,(int)Math.Round(rect.Width*s.sx),(int)Math.Round(rect.Height*sy));
                    if (dest.Left<0 || dest.Top<0 || dest.Right>w || dest.Bottom>h)
                        throw new InvalidDataException(s.name+"/"+d+"/"+j+" "+dest);
                    p.DrawImage(crop,dest,0,0,rect.Width,rect.Height,GraphicsUnit.Pixel,color);
                }
                Put(cell,g,pose,d);
                if (d>0 && d<4)
                {
                    cell.RotateFlip(RotateFlipType.RotateNoneFlipX);
                    Put(cell,g,pose,8-d);
                }
            }
        }
    }

    public static void Build(string folder, string output)
    {
        var data = File.ReadAllText(Path.Combine(folder,"registration.json"));
        var sheets = new JavaScriptSerializer().Deserialize<Sheet[]>(data);
        using (var heavy = new Bitmap(16*256,16*224))
        using (var light = new Bitmap(16*192,8*200))
        {
            // Keep only complete action sequences. Walk cycles use the original atlases.
            string[] names = { "lift", "pull", "scoop", "throw", "recover", "wail", "claw" };
            int[] counts = { 6, 5, 6, 5, 9, 9, 7 };
            int next = 0;
            using (var a = Graphics.FromImage(heavy))
            using (var b = Graphics.FromImage(light))
            for (int i=0; i<names.Length; i++)
            {
                var sheet = Array.Find(sheets, x => x.name == names[i]);
                if (sheet == null || sheet.count != counts[i]) throw new InvalidDataException(names[i]);
                using (var src = new Bitmap(Path.Combine(folder,sheet.name+".png")))
                using (var color = new ImageAttributes())
                {
                    var gain = sheet.gain;
                    var matrix = new ColorMatrix { Matrix00=gain[0], Matrix11=gain[1], Matrix22=gain[2] };
                    // Remove residual transparent matte without cutting hard outlines into fingers.
                    if (sheet.name == "claw")
                    {
                        matrix.Matrix33 = 1.10f;
                        matrix.Matrix43 = -.10f;
                    }
                    color.SetColorMatrix(matrix);
                    Pack(sheet,next,src,next<31 ? a : b,color);
                    next += sheet.count;
                }
            }
            heavy.Save(Path.Combine(output,"ossuary_heavy.png"),ImageFormat.Png);
            light.Save(Path.Combine(output,"ossuary_stride.png"),ImageFormat.Png);
        }
    }
}
'@
[CadencePack]::Build((Resolve-Path -LiteralPath $Source).Path, (Resolve-Path -LiteralPath $Output).Path)
