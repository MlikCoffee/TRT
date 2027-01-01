using System;
using System.Collections.Generic;

namespace TrtEngine
{
    /// <summary>
    /// 折线径向偏置（附加刀路用）。
    ///
    /// 做法：按「段法向 + 斜接（miter）」求偏置后的顶点。
    ///   · 开放折线：端点用首/末段的法向；中间点取前后两段法向的斜接。
    ///   · 闭合环：按环形邻居取前后两段法向的斜接；首尾重复点只算环上点，偏置后补一个与首点相同的收尾点。
    ///
    /// 斜接长度上限 MaxMiterFactor（防止近乎 180° 的折角把顶点甩飞）。
    ///
    /// 范围限制（v1）：不做自交检测、不消除小环。偏移量大于轮廓自身尺寸时可能出现自交，引擎会给出警告。
    /// </summary>
    internal static class RadialOffset
    {
        /// <summary>斜接长度相对偏移量的最大倍数（4 = 最长 4 倍偏移量）。</summary>
        private const double MaxMiterFactor = 4.0;

        /// <summary>
        /// 沿法向平移。distance &gt; 0 = 前进方向左侧，&lt; 0 = 右侧。
        /// </summary>
        public static List<Point2> Offset(IReadOnlyList<Point2> pts, bool closed, double distance)
        {
            var result = new List<Point2>(pts.Count);
            int n = pts.Count;
            if (n == 0) return result;

            if (n == 1 || Math.Abs(distance) < 1e-12)
            {
                for (int i = 0; i < n; i++) result.Add(pts[i]);
                return result;
            }

            bool ring = closed && n >= 3;
            int count = (ring && NearlySame(pts[0], pts[n - 1])) ? n - 1 : n;

            // 各段的左法向：segNormal[j] = 段 j（pts[j] → pts[j+1]）的左法向
            var segNormal = new Point2[count];
            for (int j = 0; j < count; j++)
            {
                Point2 a = pts[j];
                Point2 b = (j + 1 < count) ? pts[j + 1] : pts[0];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-12)
                {
                    segNormal[j] = new Point2(0.0, 0.0);
                }
                else
                {
                    segNormal[j] = new Point2(-dy / len, dx / len);
                }
            }

            for (int i = 0; i < count; i++)
            {
                Point2 nPrev, nNext;
                if (ring)
                {
                    nPrev = segNormal[(i - 1 + count) % count];
                    nNext = segNormal[i];
                }
                else if (i == 0)
                {
                    nPrev = nNext = segNormal[0];
                }
                else if (i == count - 1)
                {
                    nPrev = nNext = segNormal[count - 2];
                }
                else
                {
                    nPrev = segNormal[i - 1];
                    nNext = segNormal[i];
                }

                double ox, oy;
                if (!Miter(nPrev, nNext, distance, out ox, out oy))
                {
                    // 退化（段长为零 / 折角近乎反向）：退回单段法向
                    Point2 fallback = (nNext.X != 0.0 || nNext.Y != 0.0) ? nNext : nPrev;
                    ox = fallback.X * distance;
                    oy = fallback.Y * distance;
                }

                result.Add(new Point2(pts[i].X + ox, pts[i].Y + oy));
            }

            if (count < n) result.Add(result[0]);   // 闭合环补回收尾点
            return result;
        }

        /// <summary>两段法向的斜接；返回 false 表示退化，需要退回单段法向。</summary>
        private static bool Miter(Point2 n1, Point2 n2, double distance, out double ox, out double oy)
        {
            ox = 0.0;
            oy = 0.0;

            double len1 = Math.Sqrt(n1.X * n1.X + n1.Y * n1.Y);
            double len2 = Math.Sqrt(n2.X * n2.X + n2.Y * n2.Y);
            if (len1 < 1e-12 || len2 < 1e-12) return false;

            double dot = n1.X * n2.X + n1.Y * n2.Y;
            double denom = 1.0 + dot;
            if (denom < 1e-6) return false;                       // 近乎反向折角

            double sx = n1.X + n2.X;
            double sy = n1.Y + n2.Y;
            double slen = Math.Sqrt(sx * sx + sy * sy);
            if (slen < 1e-12) return false;

            double factor = distance / denom;                     // 斜接系数
            // 限制斜接长度：|sx * factor| <= MaxMiterFactor * |distance|
            double miterLen = slen * Math.Abs(factor);
            if (miterLen > MaxMiterFactor * Math.Abs(distance))
            {
                factor = Math.Sign(factor) * (MaxMiterFactor * Math.Abs(distance) / slen);
            }

            ox = sx * factor;
            oy = sy * factor;
            return true;
        }

        private static bool NearlySame(Point2 a, Point2 b)
        {
            return Math.Abs(a.X - b.X) < 1e-9 && Math.Abs(a.Y - b.Y) < 1e-9;
        }
    }
}
