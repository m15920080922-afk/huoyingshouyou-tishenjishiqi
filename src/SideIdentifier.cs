using System;

namespace HuoyingJishiqi {
    // Automatic 1P/2P side identification (zero injection):
    // 1. Learned player nickname pixel-patch sliding NCC match (works from second 0 of every future match!)
    // 2. Round-start arena ground-ring color (cyan-blue ring = self, orange-red ring = opponent!)
    // 3. Manual F8 flip instantly swaps opponent side AND learns the user's nickname patch for future auto-lock!
    internal sealed class SideIdentifier {
        public const int PatchW = 44;
        public const int PatchH = 14;

        private float[] _nickPatch;      // Zero-mean unit-norm patch of user's own "(nickname)" strip
        public bool HasNickPatch { get { return _nickPatch != null; } }
        public int OpponentSide { get; private set; } // 0 = Left(1P), 1 = Right(2P)
        public bool ManualOverrideActive { get; private set; }
        private int _autoVotesLeft;
        private int _autoVotesRight;

        public SideIdentifier() {
            OpponentSide = 1; // Default right(2P) until detected
        }

        public void ResetForNewMatch() {
            ManualOverrideActive = false;
            _autoVotesLeft = 0;
            _autoVotesRight = 0;
        }

        public void SetNickPatchRaw(byte[] raw) {
            if (raw == null || raw.Length != PatchW * PatchH) return;
            _nickPatch = Normalize(raw);
        }

        public void ClearNickPatch() {
            _nickPatch = null;
            ManualOverrideActive = false;
            _autoVotesLeft = 0;
            _autoVotesRight = 0;
        }

        public bool HasHighConfidenceAutoSide {
            get {
                return (_autoVotesLeft >= 5 && _autoVotesLeft >= _autoVotesRight + 4)
                    || (_autoVotesRight >= 5 && _autoVotesRight >= _autoVotesLeft + 4);
            }
        }

        public bool TryAutoLearnNickname(byte[] topBgra, int vpW, int vpH, int stripH, out byte[] learnedPatch) {
            learnedPatch = null;
            if (HasNickPatch || !HasHighConfidenceAutoSide || topBgra == null) return false;
            int selfSide = 1 - OpponentSide;
            learnedPatch = CaptureNicknameFromSide(topBgra, vpW, vpH, stripH, selfSide);
            return learnedPatch != null;
        }

        public byte[] CaptureNicknameFromSide(byte[] topBgra, int vpW, int vpH, int stripH, int selfSide) {
            byte[] strip = ExtractNameWhiteMask(topBgra, vpW, vpH, stripH, selfSide == 1);
            if (strip == null) return null;
            const int sh = PatchH + 4;
            int sw = strip.Length / sh;
            int rightMost = -1;
            for (int x = sw - 1; x >= 0; x--) {
                int colSum = 0;
                for (int y = 2; y < 2 + PatchH; y++) colSum += strip[y * sw + x];
                if (colSum >= 220) { rightMost = x; break; }
            }
            if (rightMost < PatchW) return null;
            int x0 = rightMost - PatchW + 1;
            byte[] patch = new byte[PatchW * PatchH];
            long sum = 0;
            for (int y = 0; y < PatchH; y++) {
                Buffer.BlockCopy(strip, (y + 2) * sw + x0, patch, y * PatchW, PatchW);
                for (int x = 0; x < PatchW; x++) sum += patch[y * PatchW + x];
            }
            float fill = (float)sum / (patch.Length * 255f);
            if (fill < 0.05f || fill > 0.72f) return null;
            float[] norm = Normalize(patch);
            if (norm == null) return null;
            _nickPatch = norm;
            return patch;
        }

        public void ToggleManual(byte[] topBgra, int vpW, int vpH, int stripH, out byte[] learnedPatch) {
            OpponentSide = (OpponentSide == 0) ? 1 : 0;
            ManualOverrideActive = true;
            learnedPatch = null;
            if (topBgra != null && vpW >= 320 && stripH >= (int)(0.08f * vpH)) {
                int selfSide = 1 - OpponentSide;
                learnedPatch = CaptureNicknameFromSide(topBgra, vpW, vpH, stripH, selfSide);
            }
        }

        public void ObserveTopStrip(byte[] topBgra, int vpW, int vpH, int stripH) {
            if (ManualOverrideActive || _nickPatch == null || topBgra == null) return;
            float sLeft = BestSlideNcc(ExtractNameWhiteMask(topBgra, vpW, vpH, stripH, false), _nickPatch);
            float sRight = BestSlideNcc(ExtractNameWhiteMask(topBgra, vpW, vpH, stripH, true), _nickPatch);
            if (sLeft > 0.56f && sLeft > sRight + 0.14f) {
                _autoVotesRight++; // Self is Left -> Opponent is Right(1)
            } else if (sRight > 0.56f && sRight > sLeft + 0.14f) {
                _autoVotesLeft++;  // Self is Right -> Opponent is Left(0)
            }
            if (_autoVotesLeft >= 4 && _autoVotesLeft > _autoVotesRight + 2) OpponentSide = 0;
            else if (_autoVotesRight >= 4 && _autoVotesRight > _autoVotesLeft + 2) OpponentSide = 1;
        }

        // Observes arena floor band (y in [0.58, 0.80]) during opening seconds of a round:
        // Your ninja always stands on a bright cyan-blue ground ring; opponent on orange-red ring!
        public void ObserveArenaGroundRings(byte[] arenaBgra, int w, int h) {
            if (ManualOverrideActive || arenaBgra == null || w < 160 || h < 40) return;
            int blueL = 0, blueR = 0, redL = 0, redR = 0;
            int half = w / 2;
            for (int y = 0; y < h; y += 2) {
                int row = y * w;
                for (int x = (int)(w * 0.12f); x < (int)(w * 0.88f); x += 3) {
                    int idx = (row + x) * 4;
                    float b = arenaBgra[idx], g = arenaBgra[idx + 1], r = arenaBgra[idx + 2];
                    bool isCyanRing = (b > 205f && g > 175f && r < 115f && (b - r) > 95f);
                    bool isRedRing = (r > 215f && g > 55f && g < 155f && b < 75f && (r - b) > 140f);
                    if (isCyanRing) { if (x < half) blueL++; else blueR++; }
                    else if (isRedRing) { if (x < half) redL++; else redR++; }
                }
            }
            if (blueL > 18 && blueL > blueR * 2 && redR > redL) _autoVotesRight++;
            else if (blueR > 18 && blueR > blueL * 2 && redL > redR) _autoVotesLeft++;

            if (_autoVotesLeft >= 4 && _autoVotesLeft > _autoVotesRight + 2) OpponentSide = 0;
            else if (_autoVotesRight >= 4 && _autoVotesRight > _autoVotesLeft + 2) OpponentSide = 1;
        }

        private static byte[] ExtractNameWhiteMask(byte[] bgra, int vpW, int vpH, int stripH, bool isRight) {
            // Exact name strip avoiding avatar hair (Left: 0.116..0.394, Right: 0.602..0.880)
            int y0 = (int)(0.035f * vpH), y1 = Math.Min(stripH, (int)(0.077f * vpH));
            int x0 = isRight ? (int)(0.602f * vpW) : (int)(0.116f * vpW);
            int x1 = isRight ? (int)(0.880f * vpW) : (int)(0.394f * vpW);
            int rw = x1 - x0, rh = y1 - y0;
            if (rw < 40 || rh < 8) return null;
            const int sw = 150;
            const int sh = PatchH + 4;
            byte[] res = new byte[sw * sh];
            // Area-averaged soft neutral-white mask preserves thin Chinese strokes across resolution & screen shake!
            for (int y = 0; y < sh; y++) {
                int syA = y0 + (y * rh) / sh;
                int syB = Math.Max(syA + 1, y0 + ((y + 1) * rh) / sh);
                if (syB > y1) syB = y1;
                for (int x = 0; x < sw; x++) {
                    int sxA = x0 + (x * rw) / sw;
                    int sxB = Math.Max(sxA + 1, x0 + ((x + 1) * rw) / sw);
                    if (sxB > x1) sxB = x1;
                    float sumW = 0f; int cnt = 0;
                    for (int sy = syA; sy < syB; sy++) {
                        int row = sy * vpW;
                        for (int sx = sxA; sx < sxB; sx++) {
                            int idx = (row + sx) * 4;
                            float b = bgra[idx], g = bgra[idx + 1], r = bgra[idx + 2];
                            float mn = Math.Min(r, Math.Min(g, b));
                            float mx = Math.Max(r, Math.Max(g, b));
                            float sat = mx - mn;
                            float wv = (mn - 165f) / 70f; if (wv < 0f) wv = 0f; if (wv > 1f) wv = 1f;
                            float sv = (65f - sat) / 45f; if (sv < 0f) sv = 0f; if (sv > 1f) sv = 1f;
                            sumW += wv * sv;
                            cnt++;
                        }
                    }
                    float avg = cnt > 0 ? (sumW / cnt) : 0f;
                    res[y * sw + x] = (byte)Math.Min(255, (int)Math.Round(avg * 255f));
                }
            }
            return res;
        }

        private static float[] Normalize(byte[] raw) {
            float[] f = new float[raw.Length];
            float sum = 0f;
            for (int i = 0; i < raw.Length; i++) { f[i] = raw[i] / 255f; sum += f[i]; }
            float mean = sum / f.Length, norm = 0f;
            for (int i = 0; i < f.Length; i++) { f[i] -= mean; norm += f[i] * f[i]; }
            if (norm < 1e-4f) return null;
            float inv = (float)(1.0 / Math.Sqrt(norm));
            for (int i = 0; i < f.Length; i++) f[i] *= inv;
            return f;
        }

        private static float BestSlideNcc(byte[] strip, float[] patch) {
            if (strip == null || patch == null) return -1f;
            const int sh = PatchH + 4;
            int sw = strip.Length / sh;
            float best = -1f;
            float[] win = new float[PatchW * PatchH];
            for (int oy = 0; oy <= 4; oy++) {
                for (int ox = 0; ox <= sw - PatchW; ox += 1) {
                    float sum = 0f;
                    for (int y = 0; y < PatchH; y++)
                        for (int x = 0; x < PatchW; x++) {
                            float v = strip[(y + oy) * sw + ox + x] / 255f;
                            win[y * PatchW + x] = v;
                            sum += v;
                        }
                    if (sum < 4.0f) continue;
                    float mean = sum / win.Length, norm = 0f;
                    for (int i = 0; i < win.Length; i++) { win[i] -= mean; norm += win[i] * win[i]; }
                    if (norm < 1e-4f) continue;
                    float dot = 0f;
                    for (int i = 0; i < win.Length; i++) dot += win[i] * patch[i];
                    float score = dot / (float)Math.Sqrt(norm);
                    if (score > best) best = score;
                }
            }
            return best;
        }
    }
}
