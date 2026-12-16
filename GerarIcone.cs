// Converte uma imagem (PNG/JPG) num .ico com vários tamanhos (entradas PNG, aceitas pelo Windows Vista em diante).
// Uso: GerarIcone.exe entrada.png saida.ico
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class GerarIcone
{
    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("Uso: GerarIcone entrada.png saida.ico"); return 1; }
        int[] tamanhos = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var imagens = new List<byte[]>();
        using (var src = Image.FromFile(args[0]))
        {
            foreach (int s in tamanhos)
            {
                using (var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(bmp))
                using (var ms = new MemoryStream())
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    double r = Math.Min((double)s / src.Width, (double)s / src.Height);
                    int w = Math.Max(1, (int)Math.Round(src.Width * r)), h = Math.Max(1, (int)Math.Round(src.Height * r));
                    g.DrawImage(src, (s - w) / 2, (s - h) / 2, w, h);
                    bmp.Save(ms, ImageFormat.Png);
                    imagens.Add(ms.ToArray());
                }
            }
        }
        using (var fs = new FileStream(args[1], FileMode.Create))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((ushort)0); bw.Write((ushort)1); bw.Write((ushort)tamanhos.Length);
            int offset = 6 + 16 * tamanhos.Length;
            for (int i = 0; i < tamanhos.Length; i++)
            {
                byte lado = (byte)(tamanhos[i] >= 256 ? 0 : tamanhos[i]);
                bw.Write(lado); bw.Write(lado); bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((ushort)1); bw.Write((ushort)32);
                bw.Write((uint)imagens[i].Length); bw.Write((uint)offset);
                offset += imagens[i].Length;
            }
            foreach (var d in imagens) bw.Write(d);
        }
        Console.WriteLine("Ícone gerado: " + args[1]);
        return 0;
    }
}
