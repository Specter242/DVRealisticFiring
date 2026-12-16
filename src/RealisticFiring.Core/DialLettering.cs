using System;
using System.Collections.Generic;

namespace RealisticFiring.Core
{
    // Steam numeral punches adapted from the companion MurphyImperial's DialLettering.
    // RF titles and the duplex legend use the same 60 × 100 cap box, Y up.
    internal static class DialLettering
    {
        internal static void Draw(byte[] pixels, int size, float cx, float cy, string text,
            float height, float stretch, bool duplex = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            float sy = height / 100, sx = sy * stretch;
            float advance = 70 * sx;
            float origin = cx - (text.Length - 1) * advance / 2 - 30 * sx;
            var points = new List<Edge>(128);
            float x = 0, y = 0, startX = 0, startY = 0;
            void Move(float a, float b) { startX = x = a; startY = y = b; }
            void Line(float a, float b)
            {
                if (y != b) points.Add(new Edge(x, y, a, b));
                x = a;
                y = b;
            }
            void Close() => Line(startX, startY);
            void Curve(float a, float b, float c, float d, float e, float f)
            {
                float ox = x, oy = y;
                for (int i = 1; i <= 12; i++)
                {
                    float t = i / 12f, u = 1 - t;
                    Line(u*u*u*ox + 3*u*u*t*a + 3*u*t*t*c + t*t*t*e,
                         u*u*u*oy + 3*u*u*t*b + 3*u*t*t*d + t*t*t*f);
                }
            }
            void Oval(float a, float b, float w, float h)
            {
                float u = w * .5523f, v = h * .5523f;
                Move(a, b+h);
                Curve(a+u,b+h, a+w,b+v, a+w,b);
                Curve(a+w,b-v, a+u,b-h, a,b-h);
                Curve(a-u,b-h, a-w,b-v, a-w,b);
                Curve(a-w,b+v, a-u,b+h, a,b+h);
            }

            foreach (char ch in text)
            {
                points.Clear();
                switch (ch)
                {
                    case '0':
                        Oval(30,50,30,51); Oval(30,50,8,45); break;
                    case '1':
                        Move(5,0); Line(5,9); Line(22,10); Line(22,79); Line(5,71);
                        Line(5,82); Line(32,100); Line(43,100);
                        Line(43,10); Line(57,9); Line(57,0); Close(); break;
                    case '2':
                        Move(1,0); Line(1,9);
                        Curve(17,34, 37,50, 37,76);
                        Curve(37,101, 10,94, 12,78);
                        Curve(29,83, 25,55, 10,62); Curve(-12,72, 6,110, 40,99); Curve(54,95, 59,85, 59,74);
                        Curve(59,49, 31,37, 14,20);
                        Line(51,20); Line(55,31); Line(60,31);
                        Line(57,0); Close(); break;
                    case '3':
                        Move(1,77); Curve(4,110, 56,109, 56,77); Curve(56,64, 49,56, 39,53);
                        Curve(70,45, 65,-2, 27,-1); Curve(10,-1, 0,9, 0,24);
                        Curve(2,39, 24,34, 20,19); Curve(11,4, 37,-5, 37,27); Curve(37,45, 32,48, 18,49);
                        Line(18,57); Curve(32,57, 35,62, 35,77);
                        Curve(35,98, 13,94, 14,80);
                        Curve(30,70, 1,53, 1,77);
                        Close(); break;
                    case '4':
                        Move(30,0); Line(30,8); Line(36,9); Line(36,24); Line(0,24); Line(0,34);
                        Line(39,100); Line(55,100); Line(55,35);
                        Line(61,35); Line(61,24); Line(55,24); Line(55,9);
                        Line(60,8); Line(60,0); Close();
                        Move(10,35); Line(36,35); Line(36,79); Close(); break;
                    case '5':
                        Move(55,100); Line(53,81); Line(15,81); Line(13,60);
                        Curve(38,75, 60,60, 60,34); Curve(60,-9, 3,-14, 0,24);
                        Curve(3,41, 28,32, 18,17); Curve(12,7, 38,-5, 37,33); Curve(37,57, 30,62, 9,49);
                        Line(3,49); Line(6,100); Close(); break;
                    case '6': case '9':
                        Move(57,96); Curve(18,108, 0,75, 0,39); Curve(0,-16, 60,-11, 60,32);
                        Curve(60,60, 38,71, 22,55);
                        Curve(23,87, 38,89, 56,90); Close();
                        Oval(30,31,9,25); break;
                    case '7':
                        Move(0,100); Line(60,100); Line(60,90); Curve(44,58, 36,25, 36,0);
                        Line(13,0); Curve(13,37, 37,65, 47,81);
                        Line(9,81); Line(5,68); Line(0,68); Close(); break;
                    case '8':
                        Move(30,101); Curve(60,101, 67,68, 45,53); Curve(71,40, 63,-1, 30,-1);
                        Curve(-3,-1, -11,37, 14,50); Curve(-7,65, 0,101, 30,101);
                        Oval(30,75,9,19);
                        Oval(30,27,10,21); break;
                    case 'M':
                        Move(0,0); Line(0,100); Line(16,100); Line(30,40); Line(45,100); Line(60,100);
                        Line(60,0); Line(42,0); Line(42,65);
                        Line(29,0); Line(24,0); Line(9,64); Line(9,0); Close(); break;
                    case 'P':
                        Move(3,0); Line(3,100); Line(31,100); Curve(70,100, 70,38, 31,38);
                        Line(23,38); Line(23,0); Close();
                        Move(23,49); Line(30,49); Curve(41,49, 41,89, 30,89);
                        Line(23,89); Close(); break;
                    case 'S':
                        Move(57,75); Curve(56,112, 1,109, 1,73); Curve(1,43, 44,46, 44,25);
                        Curve(44,6, 15,5, 12,28); Line(0,28); Curve(0,-12, 60,-11, 60,28);
                        Curve(60,60, 16,58, 16,75); Curve(16,94, 44,94, 45,75); Close(); break;
                    case 'I':
                        Move(7,0); Line(7,10); Line(21,10); Line(21,90); Line(7,90); Line(7,100);
                        Line(53,100); Line(53,90); Line(39,90); Line(39,10); Line(53,10); Line(53,0); Close(); break;
                    case 'F':
                        Move(4,0); Line(4,100); Line(60,100); Line(60,87); Line(21,87); Line(21,56);
                        Line(50,56); Line(50,43); Line(21,43); Line(21,0); Close(); break;
                    case 'T':
                        Move(0,100); Line(60,100); Line(60,87); Line(39,87); Line(39,0); Line(21,0);
                        Line(21,87); Line(0,87); Close(); break;
                    case 'O':
                        Oval(30,50,30,51); Oval(30,50,11,41); break;
                    case 'K':
                        Move(0,0); Line(0,100); Line(18,100); Line(18,55); Line(47,100); Line(60,100);
                        Line(35,60); Line(61,0); Line(40,0); Line(21,44); Line(18,39); Line(18,0); Close(); break;
                    case 'E':
                        Move(3,0); Line(3,100); Line(58,100); Line(58,87); Line(21,87); Line(21,57);
                        Line(50,57); Line(50,44); Line(21,44); Line(21,13); Line(58,13); Line(58,0); Close(); break;
                    case 'R':
                        Move(2,0); Line(2,100); Line(32,100); Curve(65,100, 69,56, 43,47);
                        Line(61,0); Line(40,0); Line(24,43); Line(21,43); Line(21,0); Close();
                        Move(21,54); Line(28,54); Curve(45,54, 45,89, 28,89); Line(21,89); Close(); break;
                    case 'N':
                        Move(1,0); Line(1,100); Line(19,100); Line(48,37); Line(48,100); Line(59,100);
                        Line(59,0); Line(45,0); Line(12,70); Line(12,0); Close(); break;
                    case 'J':
                        Move(11,100); Line(57,100); Line(57,90); Line(50,90); Line(50,25);
                        Curve(50,-10, 0,-10, 0,24); Line(12,24); Curve(12,5, 31,5, 31,24);
                        Line(31,90); Line(11,90); Close(); break;
                    case 'D':
                        Move(2,0); Line(2,100); Line(25,100); Curve(70,100, 70,0, 25,0); Close();
                        Move(21,10); Line(24,10); Curve(45,10, 45,90, 24,90); Line(21,90); Close(); break;
                    case 'U':
                        Move(1,100); Line(20,100); Line(20,29); Curve(20,3, 47,3, 47,29);
                        Line(47,100); Line(59,100); Line(59,28); Curve(59,-10, 1,-10, 1,28); Close(); break;
                    case 'B':
                        Move(2,0); Line(2,100); Line(31,100); Curve(65,100, 65,60, 43,54);
                        Curve(68,49, 67,0, 32,0); Close();
                        Move(21,59); Line(27,59); Curve(43,59, 43,90, 27,90); Line(21,90); Close();
                        Move(21,10); Line(28,10); Curve(45,10, 45,48, 28,48); Line(21,48); Close(); break;
                    case 'A':
                        Move(0,0); Line(22,100); Line(38,100); Line(60,0); Line(41,0); Line(36,23);
                        Line(16,23); Line(11,0); Close(); Move(18,35); Line(34,35); Line(26,74); Close(); break;
                    case 'W':
                        Move(0,100); Line(14,100); Line(20,39); Line(27,100); Line(37,100); Line(44,39);
                        Line(51,100); Line(61,100); Line(49,0); Line(37,0); Line(30,55); Line(23,0); Line(11,0); Close(); break;
                    case 'Z':
                        Move(3,100); Line(57,100); Line(57,89); Line(22,13); Line(58,13); Line(58,0);
                        Line(1,0); Line(1,11); Line(36,87); Line(3,87); Close(); break;
                    case 'C':
                        Move(59,71); Curve(58,116, 0,114, 0,50); Curve(0,-13, 58,-18, 59,29);
                        Line(47,29); Curve(44,-3, 20,5, 20,50); Curve(20,96, 44,103, 47,71); Close(); break;
                    case 'H':
                        Move(1,0); Line(1,100); Line(19,100); Line(19,58); Line(41,58); Line(41,100);
                        Line(59,100); Line(59,0); Line(41,0); Line(41,45); Line(19,45); Line(19,0); Close(); break;
                    case 'L':
                        Move(4,0); Line(4,100); Line(23,100); Line(23,13); Line(58,13); Line(58,0); Close(); break;
                    case '/':
                        Move(4,0); Line(45,100); Line(55,100); Line(14,0); Close(); break;
                    case 'b':
                        Move(3,0); Line(3,100); Line(21,100); Line(21,67); Curve(70,100, 70,-21, 20,4);
                        Line(3,0); Oval(30,36,10,27); break;
                    case 'a':
                        Move(4,53); Curve(4,80, 55,82, 55,50); Line(55,0); Line(39,0); Line(38,5);
                        Curve(-5,-18, -13,39, 37,44); Line(37,52); Curve(37,70, 14,67, 15,53); Close();
                        Move(37,35); Curve(13,32, 16,0, 37,13); Close(); break;
                    case 'r':
                        Move(6,0); Line(6,70); Line(24,70); Line(24,59); Curve(31,81, 59,77, 54,55);
                        Curve(51,45, 39,48, 37,58); Curve(30,62, 24,49, 24,34); Line(24,0); Close(); break;
                }
                bool flip = ch == '9';
                Fill(points, pixels, size, flip ? origin + 60*sx : origin, cy,
                    flip ? -sx : sx, flip ? -sy : sy, duplex ? ch : (char)0);
                origin += advance;
            }
        }

        private readonly struct Edge
        {
            public readonly float X, Low, High, Slope;
            public Edge(float x, float y, float a, float b)
            {
                Low = Math.Min(y,b);
                High = Math.Max(y,b);
                X = y < b ? x : a;
                Slope = (a-x)/(b-y);
            }
        }

        // Even-odd fill handles the counters. Integrate horizontal coverage
        // exactly and sample four subrows per pixel to keep hairlines smooth.
        private static void Fill(List<Edge> edges, byte[] pixels, int size, float x0, float cy,
            float sx, float sy, char tint)
        {
            var cuts = new float[edges.Count];
            int left = Math.Max(0, (int)(Math.Min(x0,x0+60*sx) - 2));
            int right = Math.Min(size-1, (int)(Math.Max(x0,x0+60*sx) + 2));
            if (right < left) return;
            var coverage = new float[right-left+1];
            float half = 52*Math.Abs(sy) + 1;
            for (int y = Math.Max(0,(int)(cy-half)); y <= Math.Min(size-1,cy+half); y++)
            {
                Array.Clear(coverage,0,coverage.Length);
                for (int sub = 0; sub < 4; sub++)
                {
                    float row = 50 + (y - cy + (sub-1.5f)*.25f)/sy;
                    int n = 0;
                    foreach (var e in edges)
                        if (row >= e.Low && row < e.High)
                            cuts[n++] = x0 + (e.X + e.Slope*(row-e.Low))*sx + .5f;
                    Array.Sort(cuts,0,n);
                    for (int k = 0; k+1 < n; k+=2)
                    {
                        float a = cuts[k], b = cuts[k+1];
                        for (int x = Math.Max(left,(int)a); x <= Math.Min(right,(int)b); x++)
                            coverage[x-left] += .25f * (Math.Min(b,x+1)-Math.Max(a,x));
                    }
                }
                for (int x = left; x <= right; x++)
                    if (coverage[x-left] > 0)
                    {
                        int p = (y * size + x) * 4;
                        // Let the enamel grain show through the paint, including the two jet colors.
                        float a = coverage[x-left] * .94f;
                        int r = tint == 'L' ? 191 : tint == 'R' ? 26 : 22;
                        int g = tint == 'R' ? 89 : 20;
                        int b = tint == 'R' ? 217 : 16;
                        pixels[p] = (byte)(pixels[p] * (1-a) + r*a);
                        pixels[p+1] = (byte)(pixels[p+1] * (1-a) + g*a);
                        pixels[p+2] = (byte)(pixels[p+2] * (1-a) + b*a);
                    }
            }
        }
    }
}
