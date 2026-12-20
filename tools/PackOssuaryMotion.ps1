param([Parameter(Mandatory)][string]$Source,
      [string]$Output)
if (!$Output) { $Output = Join-Path $PSScriptRoot '../src/DiabloDefenceRemastered/OwnAssets/monsters/ossuary_motion.png' }
$ErrorActionPreference = 'Stop'
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class MotionPack
{
    // Must match OssuaryPose.ApplyMotion. One scale per action, not per silhouette.
    const int Width = 208, Height = 204, Columns = 19;
    static void Put(Graphics g, Bitmap cell, int pose, int dir)
    {
        int slot = pose * 8 + dir;
        g.DrawImageUnscaled(cell, slot % Columns * Width, slot / Columns * Height);
    }

    static void Pack(Graphics g, string dir, string name, int start, float sx, float sy,
                     float red, float green, float blue, int[] cuts, int[] rows, int[] feet)
    {
        using (var source = new Bitmap(Path.Combine(dir,name + ".png")))
        using (var colors = new ImageAttributes())
        {
            colors.SetColorMatrix(new ColorMatrix { Matrix00=red, Matrix11=green, Matrix22=blue });
            int count = cuts.Length - 1;
            for (int d=0; d<5; ++d)
            for (int j=0; j<count; ++j)
            {
                // The opposite lead foot in slots 2..5 comes from pass.png.
                if (name=="stride" && j>=2 && j<=5) continue;
                int i = d*count+j;
                int top = d==0 ? 0 : rows[i-count], end = d==4 ? source.Height : rows[i];
                var crop = Rectangle.FromLTRB(cuts[j],top,cuts[j+1],end);
                using (var part = source.Clone(crop,PixelFormat.Format32bppArgb))
                using (var cell = new Bitmap(Width,Height))
                {
                    int x = (int)Math.Round(104+(crop.X-feet[2*i])*sx);
                    int y = (int)Math.Round(170+(top-feet[2*i+1])*sy);
                    int w = (int)Math.Round(part.Width*sx), h = (int)Math.Round(part.Height*sy);
                    using (var paint = Graphics.FromImage(cell))
                    {
                        paint.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        paint.PixelOffsetMode = PixelOffsetMode.Half;
                        paint.DrawImage(part,new Rectangle(x,y,w,h),0,0,part.Width,part.Height,GraphicsUnit.Pixel,colors);
                    }
                    int opaque = 0;
                    for (int u=0; u<Width; ++u)
                    for (int v=0; v<Height; ++v)
                        if (cell.GetPixel(u,v).A>72)
                        {
                            if (u<2 || v<2 || u>=Width-2 || v>=Height-2)
                                throw new Exception("edge "+name+"/"+d+"/"+j);
                            opaque++;
                        }
                    if (opaque<950) throw new Exception("empty "+name+"/"+d+"/"+j);
                    Put(g,cell,start+j,d);
                    if (d>0 && d<4)
                    {
                        cell.RotateFlip(RotateFlipType.RotateNoneFlipX);
                        Put(g,cell,start+j,8-d);
                    }
                }
            }
        }
    }
    public static void Build(string dir,string output)
    {
        using (var atlas = new Bitmap(Columns*Width,20*Height))
        using (var g = Graphics.FromImage(atlas))
        {
            // Horizontal cuts, per-column row boundaries, then authored (x,y) root anchors.
            Pack(g, dir, "stride", 0, 0.75f, 0.836f, 0.91f, 0.9f, 0.88f,
                new[]{0,275,494,716,913,1124,1332,1529,1774},
                new[]{181,180,180,179,181,180,180,180, 356,354,356,355,356,356,355,355, 532,532,532,532,533,532,532,532, 709,709,708,704,709,709,709,707},
                new[]{165,171,391,172,609,174,825,171,1031,171,1234,172,1439,174,1636,171,
                       167,348,390,347,605,350,822,348,1031,348,1232,349,1432,350,1631,348,
                       168,525,390,525,605,527,823,523,1030,525,1231,525,1431,525,1632,523,
                       163,696,387,698,603,700,816,697,1027,697,1230,696,1431,700,1630,696,
                       163,866,384,870,599,870,815,870,1019,867,1221,869,1420,873,1626,869});
            Pack(g, dir, "fall", 8, 0.785f, 0.886f, 0.87f, 0.86f, 0.85f,
                new[]{0,230,445,651,873,1104,1328,1552,1774},
                new[]{177,177,177,177,177,177,177,177, 354,354,354,354,354,354,354,354, 532,532,532,532,532,532,532,532, 709,709,709,709,709,709,709,709},
                new[]{132,170,351,169,568,171,785,169,1006,169,1225,169,1448,171,1670,170,
                       129,345,345,342,560,345,776,344,998,345,1220,345,1444,345,1665,345,
                       121,523,334,520,554,522,768,521,995,524,1213,524,1439,523,1664,523,
                       119,696,336,696,553,696,763,695,993,699,1210,699,1438,699,1661,698,
                       122,873,340,874,556,876,772,876,995,878,1213,878,1440,878,1661,878});
            Pack(g, dir, "maul", 16, 0.625f, 0.645f, 0.91f, 0.89f, 0.86f,
                new[]{0,260,487,745,992,1254},
                new[]{250,250,250,250,250, 501,501,501,501,501, 752,752,752,752,752, 1003,1003,1003,1003,1003},
                new[]{147,226,394,226,641,226,887,229,1125,226,
                       144,470,393,469,641,470,888,470,1125,470,
                       147,717,389,718,635,719,881,719,1130,718,
                       142,961,382,961,629,961,878,962,1133,961,
                       141,1209,382,1209,620,1210,871,1211,1130,1210});
            Pack(g, dir, "feast", 21, 0.526f, 0.542f, 0.9f, 0.89f, 0.87f,
                new[]{0,270,551,834,1122},
                new[]{280,280,280,280, 560,560,560,560, 841,841,841,841, 1121,1121,1121,1121},
                new[]{152,269,424,268,697,254,974,254,
                       154,544,429,541,704,534,978,534,
                       155,821,426,821,708,820,980,820,
                       149,1099,420,1100,704,1103,976,1101,
                       146,1380,421,1381,699,1382,971,1380});
            Pack(g, dir, "leap", 25, 0.575f, 0.68f, 0.92f, 0.89f, 0.87f,
                new[]{0,254,489,709,945,1177,1402},
                new[]{237,236,229,236,236,233, 448,448,442,448,448,448, 673,673,654,673,673,670, 897,887,868,894,897,883},
                new[]{157,227,391,227,607,220,834,227,1072,226,1289,223,
                       154,437,371,438,589,428,823,439,1066,436,1284,435,
                       152,645,366,645,586,631,821,646,1064,644,1282,643,
                       149,860,366,859,585,848,821,859,1063,858,1280,858,
                       154,1094,377,1094,601,1073,833,1094,1067,1091,1289,1093});
            Pack(g, dir, "knife", 31, 0.536f, 0.693f, 0.88f, 0.86f, 0.84f,
                new[]{0,276,479,678,937,1137,1374},
                new[]{229,229,229,229,229,229, 455,456,456,458,457,455, 681,681,681,683,683,682, 916,916,915,916,915,916},
                new[]{184,167,399,168,611,168,817,170,1027,168,1228,168,
                       177,396,399,396,610,396,824,394,1027,396,1225,396,
                       176,637,397,636,607,636,824,634,1029,636,1228,637,
                       167,862,392,860,598,863,822,864,1025,862,1218,862,
                       172,1086,382,1086,590,1086,808,1091,1012,1086,1221,1086});
            Pack(g, dir, "roll", 37, 0.557f, 0.633f, 0.9f, 0.9f, 0.89f,
                new[]{0,245,430,669,900,1112,1319,1536},
                new[]{204,204,204,204,204,204,204, 408,409,409,409,409,409,409, 608,614,614,614,614,614,612, 817,819,819,819,819,819,819},
                new[]{139,146,347,147,561,146,789,145,1006,148,1215,147,1426,146,
                       131,351,339,351,553,347,789,347,1004,351,1209,351,1424,351,
                       132,560,332,556,550,556,787,556,1005,562,1218,565,1425,564,
                       124,767,332,766,546,766,779,770,1003,772,1216,778,1428,778,
                       120,967,327,975,540,970,768,971,999,983,1205,984,1421,987});
            Pack(g, dir, "jump", 44, 0.305f, 0.309f, 0.8f, 0.74f, 0.64f,
                new[]{0,325,644,1024},
                new[]{307,307,307, 614,614,614, 908,895,921, 1209,1193,1228},
                new[]{186,205,509,156,846,193,
                       187,511,503,454,839,510,
                       181,831,492,767,838,808,
                       189,1102,496,1042,847,1059,
                       187,1420,509,1365,834,1408});
            Pack(g, dir, "pass", 2, 0.505f, 0.543f, 0.94f, 0.925f, 0.89f,
                new[]{0,290,560,824,1122},
                new[]{280,281,281,281, 560,559,560,560, 838,839,839,839, 1113,1118,1119,1118},
                new[]{165,264,434,264,697,266,961,268,
                       164,541,429,538,697,540,959,542,
                       165,817,436,811,705,815,965,818,
                       157,1090,428,1087,701,1092,965,1094,
                       166,1358,435,1364,697,1368,962,1370});
            g.Flush();
            atlas.Save(output,ImageFormat.Png);
        }
    }
}
'@
[MotionPack]::Build((Resolve-Path $Source).Path, $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output))
