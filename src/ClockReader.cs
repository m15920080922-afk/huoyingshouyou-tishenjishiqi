using System;

namespace HuoyingJishiqi {
    internal struct ClockReading {
        public bool Valid;
        public double Seconds;     // 0.00 .. 60.00
        public bool IsDecimal;     // true when < 10.00 (orange-white X.XX format)
        public float Confidence;   // 0..1 template NCC
        public bool MaskChanged;   // true when foreground glyph differs sharply from previous valid frame
        public int RoundBannerHash;// fingerprint of "第X回" digit region for round-change detection
        public bool HasRoundBanner;
    }

    internal sealed class ClockReader {
        private const int CW = 120;
        private const int CH = 64;
        private readonly byte[] _prevMask = new byte[CW * CH];
        private bool _hasPrevMask;

        // Reads top center clock (x in [0.44, 0.56], y in [0.064, 0.180]) and round banner (y in [0.015, 0.062]).
        public ClockReading Read(byte[] bgra, int vpW, int vpH, int stripH) {
            ClockReading cr = new ClockReading();
            if (bgra == null || vpW < 320 || vpH < 180 || stripH < (int)(0.185f * vpH)) return cr;

            ReadRoundBanner(bgra, vpW, vpH, stripH, out cr.HasRoundBanner, out cr.RoundBannerHash);

            int x0 = (int)(0.440f * vpW), x1 = (int)(0.560f * vpW);
            int y0 = (int)(0.064f * vpH), y1 = Math.Min(stripH, (int)(0.180f * vpH));
            int rw = x1 - x0, rh = y1 - y0;
            if (rw < 24 || rh < 16) return cr;

            // Resample ROI to canonical 120x64 with bilinear interpolation (preserves thin crimson outlines!)
            float[] rr = new float[CW * CH];
            float[] gg = new float[CW * CH];
            float[] bb = new float[CW * CH];
            float[] luma = new float[CW * CH];
            int[] histR = new int[256];

            for (int y = 0; y < CH; y++) {
                float fy = y0 + (y + 0.5f) * rh / CH - 0.5f;
                int sy0 = Math.Max(y0, Math.Min(y1 - 1, (int)Math.Floor(fy)));
                int sy1 = Math.Min(y1 - 1, sy0 + 1);
                float wy = fy - sy0; if (wy < 0f) wy = 0f; if (wy > 1f) wy = 1f;
                int row0 = sy0 * vpW, row1 = sy1 * vpW;
                for (int x = 0; x < CW; x++) {
                    float fx = x0 + (x + 0.5f) * rw / CW - 0.5f;
                    int sx0 = Math.Max(x0, Math.Min(x1 - 1, (int)Math.Floor(fx)));
                    int sx1 = Math.Min(x1 - 1, sx0 + 1);
                    float wx = fx - sx0; if (wx < 0f) wx = 0f; if (wx > 1f) wx = 1f;
                    int i00 = (row0 + sx0) * 4, i10 = (row0 + sx1) * 4;
                    int i01 = (row1 + sx0) * 4, i11 = (row1 + sx1) * 4;
                    float w00 = (1f - wx) * (1f - wy), w10 = wx * (1f - wy), w01 = (1f - wx) * wy, w11 = wx * wy;
                    float b = bgra[i00] * w00 + bgra[i10] * w10 + bgra[i01] * w01 + bgra[i11] * w11;
                    float g = bgra[i00 + 1] * w00 + bgra[i10 + 1] * w10 + bgra[i01 + 1] * w01 + bgra[i11 + 1] * w11;
                    float r = bgra[i00 + 2] * w00 + bgra[i10 + 2] * w10 + bgra[i01 + 2] * w01 + bgra[i11 + 2] * w11;
                    int di = y * CW + x;
                    rr[di] = r; gg[di] = g; bb[di] = b;
                    luma[di] = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                    histR[(int)Math.Min(255f, r)]++;
                }
            }

            // 95th percentile R for Summer Itachi red/dark adaptive scaling
            int target = (int)(CW * CH * 0.95f), acc = 0, p95 = 240;
            for (int i = 0; i < 256; i++) { acc += histR[i]; if (acc >= target) { p95 = i; break; } }
            float scale = p95 / 240f;
            if (scale < 0.55f) scale = 0.55f;
            if (scale > 1.0f) scale = 1.0f;

            bool[] isOutline = new bool[CW * CH];
            bool[] isFill = new bool[CW * CH];
            for (int i = 0; i < CW * CH; i++) {
                float r = rr[i], g = gg[i], b = bb[i], l = luma[i];
                isOutline[i] = (l < 82f * scale) || (r < 148f * scale && g < 56f * scale && b < 62f * scale);
                isFill[i] = (r > 180f * scale && g > 170f * scale && b > 165f * scale)
                         || (r > 185f * scale && g > 35f * scale && (r - b) > 35f * scale);
            }

            // Stage 1: Border floodfill (separates enclosed digits from white explosions / cyan flashes!)
            byte[] mask1 = ExtractFloodfillMask(isOutline, isFill);
            ClockReading r1 = DecodeMask(mask1, rr, gg, bb, scale);
            if (r1.Valid && r1.Confidence >= 0.58f) {
                r1.HasRoundBanner = cr.HasRoundBanner;
                r1.RoundBannerHash = cr.RoundBannerHash;
                r1.MaskChanged = CheckMaskDelta(mask1);
                return r1;
            }

            // Stage 2 fallback: Near-outline fill (handles softened outline on lower-res / compressed streams)
            byte[] mask2 = ExtractNearOutlineMask(isOutline, isFill);
            ClockReading r2 = DecodeMask(mask2, rr, gg, bb, scale);
            ClockReading best = (r2.Confidence > r1.Confidence) ? r2 : r1;
            byte[] bestMask = (r2.Confidence > r1.Confidence) ? mask2 : mask1;
            best.HasRoundBanner = cr.HasRoundBanner;
            best.RoundBannerHash = cr.RoundBannerHash;
            if (best.Valid) best.MaskChanged = CheckMaskDelta(bestMask);
            return best;
        }

        private static byte[] ExtractFloodfillMask(bool[] isOutline, bool[] isFill) {
            bool[] bg = new bool[CW * CH];
            int[] qx = new int[CW * CH];
            int[] qy = new int[CW * CH];
            int head = 0, tail = 0;

            for (int x = 0; x < CW; x++) {
                int i0 = x, i1 = (CH - 1) * CW + x;
                if (!isOutline[i0] && !bg[i0]) { bg[i0] = true; qx[tail] = x; qy[tail] = 0; tail++; }
                if (!isOutline[i1] && !bg[i1]) { bg[i1] = true; qx[tail] = x; qy[tail] = CH - 1; tail++; }
            }
            for (int y = 0; y < CH; y++) {
                int i0 = y * CW, i1 = y * CW + (CW - 1);
                if (!isOutline[i0] && !bg[i0]) { bg[i0] = true; qx[tail] = 0; qy[tail] = y; tail++; }
                if (!isOutline[i1] && !bg[i1]) { bg[i1] = true; qx[tail] = CW - 1; qy[tail] = y; tail++; }
            }

            while (head < tail) {
                int cx = qx[head], cy = qy[head]; head++;
                if (cx > 0) { int ni = cy * CW + (cx - 1); if (!bg[ni] && !isOutline[ni]) { bg[ni] = true; qx[tail] = cx - 1; qy[tail] = cy; tail++; } }
                if (cx + 1 < CW) { int ni = cy * CW + (cx + 1); if (!bg[ni] && !isOutline[ni]) { bg[ni] = true; qx[tail] = cx + 1; qy[tail] = cy; tail++; } }
                if (cy > 0) { int ni = (cy - 1) * CW + cx; if (!bg[ni] && !isOutline[ni]) { bg[ni] = true; qx[tail] = cx; qy[tail] = cy - 1; tail++; } }
                if (cy + 1 < CH) { int ni = (cy + 1) * CW + cx; if (!bg[ni] && !isOutline[ni]) { bg[ni] = true; qx[tail] = cx; qy[tail] = cy + 1; tail++; } }
            }

            byte[] mask = new byte[CW * CH];
            for (int i = 0; i < CW * CH; i++) mask[i] = (isFill[i] && !bg[i]) ? (byte)1 : (byte)0;
            return mask;
        }

        private static byte[] ExtractNearOutlineMask(bool[] isOutline, bool[] isFill) {
            int[] integ = new int[(CH + 1) * (CW + 1)];
            for (int y = 0; y < CH; y++) {
                int rowSum = 0;
                for (int x = 0; x < CW; x++) {
                    if (isOutline[y * CW + x]) rowSum++;
                    integ[(y + 1) * (CW + 1) + (x + 1)] = integ[y * (CW + 1) + (x + 1)] + rowSum;
                }
            }
            byte[] mask = new byte[CW * CH];
            const int rad = 9;
            for (int y = 0; y < CH; y++) {
                int y0 = Math.Max(0, y - rad), y1 = Math.Min(CH, y + rad + 1);
                for (int x = 0; x < CW; x++) {
                    if (!isFill[y * CW + x]) continue;
                    int x0 = Math.Max(0, x - rad), x1 = Math.Min(CW, x + rad + 1);
                    int cnt = integ[y1 * (CW + 1) + x1] - integ[y0 * (CW + 1) + x1]
                            - integ[y1 * (CW + 1) + x0] + integ[y0 * (CW + 1) + x0];
                    if (cnt >= 8) mask[y * CW + x] = 1;
                }
            }
            return mask;
        }

        private static ClockReading DecodeMask(byte[] mask, float[] rr, float[] gg, float[] bb, float scale) {
            ClockReading cr = new ClockReading();
            int orangeCnt = 0, totalCnt = 0;
            int[] col = new int[CW];
            for (int y = 0; y < CH; y++) {
                for (int x = 0; x < CW; x++) {
                    int i = y * CW + x;
                    if (mask[i] != 0) {
                        col[x]++;
                        totalCnt++;
                        if (rr[i] > 185f * scale && gg[i] < 155f * scale && bb[i] < 95f * scale) orangeCnt++;
                    }
                }
            }
            if (totalCnt < 45) return cr;
            bool isDec = totalCnt > 80 && ((float)orangeCnt / totalCnt) > 0.22f;

            // Find active X spans
            int[] sStart = new int[16];
            int[] sEnd = new int[16];
            int sCount = 0;
            bool inS = false; int cur0 = 0;
            for (int x = 0; x < CW; x++) {
                if (col[x] >= 2 && !inS) { cur0 = x; inS = true; }
                else if (col[x] < 2 && inS) {
                    if (x - cur0 >= 3 && sCount < 16) { sStart[sCount] = cur0; sEnd[sCount] = x; sCount++; }
                    inS = false;
                }
            }
            if (inS && CW - cur0 >= 3 && sCount < 16) { sStart[sCount] = cur0; sEnd[sCount] = CW; sCount++; }

            if (isDec && sCount >= 3) {
                int[] bStart = new int[8], bEnd = new int[8];
                int bCount = 0;
                for (int i = 0; i < sCount; i++) {
                    int hSpan = SpanHeight(mask, sStart[i], sEnd[i]);
                    if (hSpan >= 14 && bCount < 8) { bStart[bCount] = sStart[i]; bEnd[bCount] = sEnd[i]; bCount++; }
                }
                if (bCount == 2 && (bEnd[1] - bStart[1]) > 24) {
                    int a = bStart[1], b0 = bEnd[1];
                    int m0 = a + (b0 - a) / 3, m1 = a + 2 * (b0 - a) / 3;
                    int sp = MinCol(col, m0, m1);
                    bStart[2] = sp; bEnd[2] = b0; bEnd[1] = sp; bCount = 3;
                }
                if (bCount == 3) {
                    float c0, c1, c2;
                    int d0 = MatchSpan(mask, bStart[0], bEnd[0], out c0);
                    int d1 = MatchSpan(mask, bStart[1], bEnd[1], out c1);
                    int d2 = MatchSpan(mask, bStart[2], bEnd[2], out c2);
                    float conf = Math.Min(c0, Math.Min(c1, c2));
                    if (d0 >= 0 && d1 >= 0 && d2 >= 0 && conf >= 0.48f) {
                        cr.Valid = true;
                        cr.IsDecimal = true;
                        cr.Seconds = d0 + d1 * 0.1 + d2 * 0.01;
                        cr.Confidence = conf;
                        return cr;
                    }
                }
            }

            // Integer 2-digit mode (10..60)
            int lx = -1, rx = -1;
            for (int x = 0; x < CW; x++) if (col[x] >= 2) { if (lx < 0) lx = x; rx = x + 1; }
            if (lx < 0 || (rx - lx) < 14 || (rx - lx) > 106) return cr;
            int span = rx - lx;
            int split = MinCol(col, lx + (int)(span * 0.32f), lx + (int)(span * 0.68f));
            float sc0, sc1;
            int dig0 = MatchSpan(mask, lx, split, out sc0);
            int dig1 = MatchSpan(mask, split, rx, out sc1);
            float minSc = Math.Min(sc0, sc1);
            if (dig0 >= 0 && dig1 >= 0 && minSc >= 0.48f) {
                int val = dig0 * 10 + dig1;
                if (val >= 0 && val <= 99) {
                    cr.Valid = true;
                    cr.IsDecimal = false;
                    cr.Seconds = val;
                    cr.Confidence = minSc;
                }
            }
            return cr;
        }

        private static int SpanHeight(byte[] mask, int x0, int x1) {
            int minY = CH, maxY = -1;
            for (int y = 0; y < CH; y++)
                for (int x = x0; x < x1; x++)
                    if (mask[y * CW + x] != 0) { if (y < minY) minY = y; if (y > maxY) maxY = y; }
            return maxY >= minY ? (maxY - minY + 1) : 0;
        }

        private static int MinCol(int[] col, int a, int b) {
            if (a < 0) a = 0; if (b >= CW) b = CW - 1;
            int best = a, bv = col[a];
            for (int x = a + 1; x <= b; x++) if (col[x] < bv) { bv = col[x]; best = x; }
            return best;
        }

        private static int MatchSpan(byte[] mask, int x0, int x1, out float bestScore) {
            bestScore = -1f;
            int by0 = CH, by1 = -1, bx0 = CW, bx1 = -1, cnt = 0;
            for (int y = 0; y < CH; y++)
                for (int x = x0; x < x1; x++)
                    if (mask[y * CW + x] != 0) {
                        if (y < by0) by0 = y; if (y > by1) by1 = y;
                        if (x < bx0) bx0 = x; if (x > bx1) bx1 = x;
                        cnt++;
                    }
            if (cnt < 12 || by1 <= by0 || bx1 <= bx0) return -1;

            int bw = bx1 - bx0 + 1, bh = by1 - by0 + 1;
            int tw = DigitTemplates.W, th = DigitTemplates.H;
            float[] patch = new float[tw * th];
            float sum = 0f;
            for (int y = 0; y < th; y++) {
                float sy = by0 + (y + 0.5f) * bh / th - 0.5f;
                int iy = Math.Max(by0, Math.Min(by1, (int)Math.Round(sy)));
                for (int x = 0; x < tw; x++) {
                    float sx = bx0 + (x + 0.5f) * bw / tw - 0.5f;
                    int ix = Math.Max(bx0, Math.Min(bx1, (int)Math.Round(sx)));
                    float v = mask[iy * CW + ix] != 0 ? 1f : 0f;
                    patch[y * tw + x] = v;
                    sum += v;
                }
            }
            float mean = sum / patch.Length;
            float norm = 0f;
            for (int i = 0; i < patch.Length; i++) { patch[i] -= mean; norm += patch[i] * patch[i]; }
            if (norm < 1e-4f) return -1;
            float inv = (float)(1.0 / Math.Sqrt(norm));
            for (int i = 0; i < patch.Length; i++) patch[i] *= inv;

            int bestD = -1;
            for (int d = 0; d < 10; d++) {
                float[] tpl = DigitTemplates.Data[d];
                float dot = 0f;
                for (int i = 0; i < patch.Length; i++) dot += patch[i] * tpl[i];
                if (dot > bestScore) { bestScore = dot; bestD = d; }
            }
            return bestD;
        }

        private bool CheckMaskDelta(byte[] mask) {
            if (!_hasPrevMask) {
                Buffer.BlockCopy(mask, 0, _prevMask, 0, mask.Length);
                _hasPrevMask = true;
                return true;
            }
            int diff = 0, union = 0;
            for (int i = 0; i < mask.Length; i++) {
                if (mask[i] != 0 || _prevMask[i] != 0) union++;
                if (mask[i] != _prevMask[i]) diff++;
            }
            float ratio = union > 20 ? (float)diff / union : 0f;
            bool changed = ratio > 0.16f;
            if (changed) Buffer.BlockCopy(mask, 0, _prevMask, 0, mask.Length);
            return changed;
        }

        private static void ReadRoundBanner(byte[] bgra, int vpW, int vpH, int stripH, out bool hasBanner, out int hash) {
            // "第X回" sits centered at x in [0.465, 0.535], y in [0.014, 0.056]
            int y0 = (int)(0.014f * vpH), y1 = Math.Min(stripH, (int)(0.056f * vpH));
            int x0 = (int)(0.468f * vpW), x1 = (int)(0.532f * vpW);
            int orangeWord = 0, whiteDigit = 0;
            int bits = 0;
            int dx0 = (int)(0.491f * vpW), dx1 = (int)(0.510f * vpW);
            for (int y = y0; y < y1; y++) {
                for (int x = x0; x < x1; x++) {
                    int idx = (y * vpW + x) * 4;
                    float b = bgra[idx], g = bgra[idx + 1], r = bgra[idx + 2];
                    if (r > 180f && g > 50f && g < 160f && b < 80f) orangeWord++;
                    if (x >= dx0 && x <= dx1 && r > 205f && g > 200f && b > 195f) whiteDigit++;
                }
            }
            // Coarse 4x4 grid hash of the white round number ("1", "2", "3", "4", "5")
            for (int gy = 0; gy < 4; gy++) {
                for (int gx = 0; gx < 4; gx++) {
                    int sy = y0 + ((gy * 2 + 1) * (y1 - y0)) / 8;
                    int sx = dx0 + ((gx * 2 + 1) * (dx1 - dx0)) / 8;
                    int idx = (sy * vpW + sx) * 4;
                    if (bgra[idx + 2] > 190 && bgra[idx + 1] > 185 && bgra[idx] > 180)
                        bits |= (1 << (gy * 4 + gx));
                }
            }
            int area = Math.Max(1, (x1 - x0) * (y1 - y0));
            hasBanner = ((float)orangeWord / area) > 0.04f && whiteDigit >= 6;
            hash = bits;
        }
    }
}
