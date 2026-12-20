param([Parameter(Mandatory)][string]$Source, [string]$RushSource, [switch]$BossOnly, [switch]$TroopsOnly)
$ErrorActionPreference = 'Stop'
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

public static class OssuaryActions
{
    // Register on the ankle axis. The larger boss uses three source pixels per world pixel.
    static void Pack(Bitmap atlas, string file, int start, double scale, int[] x, int[] y,
                     int[] ankle, int[] floor, params int[] poses)
    {
        bool boss = atlas.Width == 336 * 12;
        int W = boss ? 336 : 256, H = W;
        if (boss) scale *= 1.5;
        using (var source = new Bitmap(file))
        for (int row = 0; row < 5; row++)
        for (int j = 0; j < poses.Length; j++)
        {
            int i = poses[j];
            var crop = Rectangle.FromLTRB(x[i], y[row], x[i+1], y[row+1]);
            int pivot = ankle.Length > poses.Length ? ankle[row * poses.Length + j] : ankle[j];
            // 2x troop anchors follow the idle feet, including the offset below the world origin.
            double sx = boss ? scale : start == 0 ? .56 : .555;
            int foot = boss ? 300 : 200 + (start == 0 ? KnifeGround : RollGround)[row];
            var target = new Rectangle(W/2 + (int)Math.Round((crop.X - pivot) * sx),
                                       foot + (int)Math.Round((crop.Y - floor[row]) * scale),
                                       (int)Math.Round(crop.Width * sx), (int)Math.Round(crop.Height * scale));
            using (var cell = new Bitmap(W,H))
            using (var part = source.Clone(crop,PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(cell))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    if (!boss && start == 0) PackArcher(g, part, target, crop, row*4+j);
                    else g.DrawImage(part,target);
                }
                int pixels = 0;
                for (int a=0; a<W; a+=2)
                for (int b=0; b<H; b+=2)
                    if (cell.GetPixel(a,b).A > 100)
                    {
                        if (a<2 || a>=W-2 || b<2 || b>=H-2) throw new Exception("edge "+file+" "+row+" "+i);
                        pixels++;
                    }
                if (pixels < 350) throw new Exception("empty "+file);
                using (var g = Graphics.FromImage(atlas))
                {
                    Put(g, cell, start+j, row);
                    if (row>0 && row<4)
                    {
                        cell.RotateFlip(RotateFlipType.RotateNoneFlipX);
                        Put(g, cell, start+j, 8-row);
                    }
                }
            }
        }
    }

    static readonly int[] KnifeGround = {21,17,10,13,18};
    static readonly int[] RollGround = {26,20,16,6,10};

    // Skull sockets in knife.png. Keep the neck joint fixed and use one skull scale
    // for every direction and every pose. The dagger and bow stay on the body layer.
    static readonly Point[] Neck = {
        new Point(163,77),new Point(425,71),new Point(703,74),new Point(963,77),
        new Point(147,347),new Point(406,343),new Point(678,349),new Point(945,351),
        new Point(148,618),new Point(405,616),new Point(663,619),new Point(939,622),
        new Point(151,891),new Point(398,878),new Point(654,890),new Point(940,893),
        new Point(156,1170),new Point(414,1154),new Point(675,1169),new Point(944,1172)
    };
    static void PackArcher(Graphics g, Bitmap part, Rectangle target, Rectangle crop, int index)
    {
        Point neck = Neck[index];
        int split = neck.Y - crop.Y;
        float joint = target.Y + split * target.Height / (float)part.Height;
        float axis = (neck.X - crop.X) / (float)part.Width;
        const float head = .475f;
        var body = new RectangleF(target.X, joint, target.Width, target.Bottom - joint);
        g.DrawImage(part, body, new RectangleF(0,split,part.Width,part.Height-split), GraphicsUnit.Pixel);
        var skull = new RectangleF(target.X + axis*(target.Width-part.Width*head),
            joint - split*head, part.Width*head, (split+2)*head);
        g.DrawImage(part, skull, new RectangleF(0,0,part.Width,split+2), GraphicsUnit.Pixel);
    }

    // Keep the first twelve poses in their original cells. Six more poses fit below them within 4096.
    static void Put(Graphics g, Bitmap cell, int pose, int dir)
    {
        int col = pose, row = dir;
        if (cell.Width == 336 && pose >= 12)
        {
            int slot = (pose-12)*8 + dir;
            col = slot%12;
            row = 8 + slot/12;
        }
        g.DrawImageUnscaled(cell,col*cell.Width,row*cell.Height);
    }

    public static void Build(string dir, string output, string rushDir, bool bossOnly)
    {
        using (var a = new Bitmap(336*12,336*12))
        {
            Pack(a,Path.Combine(dir,"rot.png"),0,.74,
                new[]{0,232,460,685,900,1141,1374},new[]{0,222,442,666,897,1145},
                new[]{123,578,1026,1252, 118,578,1026,1262, 120,581,1028,1262, 122,580,1025,1260, 124,578,1026,1254},
                new[]{207,425,650,874,1110},0,2,4,5);
            Pack(a,Path.Combine(dir,"stride.png"),4,.55,
                new[]{0,287,554,826,1122},new[]{0,282,555,830,1101,1402},
                new[]{162,426,692,960},new[]{266,539,815,1085,1371},0,1,2,3);
            Pack(a,Path.Combine(dir,"fall.png"),8,.69,
                new[]{0,344,650,998,1374},new[]{0,238,471,700,924,1145},
                new[]{178,511,846,1171},new[]{229,462,691,916,1126},0,1,2,3);
            Pack(a,Path.Combine(dir,"rot.png"),12,.74,
                new[]{0,232,460,685,900},new[]{0,222,442,666,897,1145},
                new[]{798,793,786,799,800},new[]{207,425,650,874,1110},3);
            Pack(a,Path.Combine(rushDir,"rush.png"),13,.61,
                new[]{0,269,500,736,1011,1263},new[]{0,263,518,757,995,1246},
                new[]{143,386,636,881,1135, 139,386,635,882,1137, 135,394,635,884,1147,
                      146,389,632,883,1144, 142,381,619,875,1133},
                new[]{246,497,733,974,1216},0,1,2,3,4);
            a.Save(Path.Combine(output,"bosses/rotfeast_actions.png"),ImageFormat.Png);
        }
        if (bossOnly) return;
        BuildTroops(dir,output);
        using (var wounds = new Bitmap(Path.Combine(dir,"wounds.png")))
        using (var small = new Bitmap(wounds,384,256))
            small.Save(Path.Combine(output,"monsters/ossuary_wounds.png"),ImageFormat.Png);
    }

    public static void BuildTroops(string dir, string output)
    {
        using (var b = new Bitmap(256*9,256*8))
        {
            Pack(b,Path.Combine(dir,"knife.png"),0,.60,
                new[]{0,286,510,831,1122},new[]{0,280,555,823,1102,1402},
                new[]{163,427,702,965, 158,429,704,966, 157,428,710,964, 155,427,709,963, 160,426,694,963},
                new[]{255,532,805,1081,1353},0,1,2,3);
            Pack(b,Path.Combine(dir,"roll.png"),4,.625,
                new[]{0,245,492,756,1035,1268},new[]{0,258,497,743,984,1241},
                new[]{137,382,624,884,1136},new[]{231,473,718,958,1199},0,1,2,3,4);
            b.Save(Path.Combine(output,"monsters/ossuary_actions.png"),ImageFormat.Png);
        }
    }
}
'@
$assets = (Resolve-Path "$PSScriptRoot/../src/DiabloDefenceRemastered/OwnAssets").Path
if ($TroopsOnly) {
    if ($BossOnly) { throw 'Choose either TroopsOnly or BossOnly' }
    [OssuaryActions]::BuildTroops((Resolve-Path $Source).Path, $assets)
    return
}
if (!$RushSource) { $RushSource = $Source }
[OssuaryActions]::Build((Resolve-Path $Source).Path, $assets,
                        (Resolve-Path $RushSource).Path, $BossOnly.IsPresent)
