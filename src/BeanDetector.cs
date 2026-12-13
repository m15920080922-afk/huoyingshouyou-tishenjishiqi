using System;

namespace HuoyingJishiqi {
    internal struct SideBeanReading {
        public bool Valid;          // Monotonic & clean (not occluded by VFX)
        public int Count;           // 0..6
        public int MaxSlots;        // 4 or 6
        public int ColorKind;       // 0=blue, 1=gold, 2=red6, 3=purple
        public float RowY;          // Detected normalized Y (0.113 normal or ~0.128 energy-bar ninja)
        public bool HasHpBar;       // Battle HUD indicator (independent of bean color!)
        public float HpRatio;       // Estimated HP fill fraction 0..1
        public bool HasSixSlotEvidence;
        public int DarkEmptyMask;   // Bitmask of slots 0..5 that are genuinely dark empty cores (not mid-glow/recolor!)
    }

    internal struct FrameHudObservation {
        public SideBeanReading Left;
        public SideBeanReading Right;
        public bool GlobalFlashOrTint;
        public float FrameLumaMean;
        public float FrameRedBias;
    }

    // Universal 4/6-bean + gold/blue/purple/red/flame detector operating on top HUD BGRA strip (y in [0, 0.20*H]).
    internal sealed class BeanDetector {
        private const float BaseInnerX = 0.1100f;
        private const float SlotPitchX = 0.01565f;
        private float _prevLuma = -1f;
        private float _prevRedBias = 0f;

        // TopStrip covers x in [0, W], y in [0, stripH] where stripH = round(0.20 * vpH).
        public FrameHudObservation AnalyzeTopStrip(byte[] bgra, int vpW, int vpH, int stripH, int prevLeftSlots, int prevRightSlots) {
            FrameHudObservation obs = new FrameHudObservation();
            if (bgra == null || vpW < 320 || vpH < 180 || stripH < 36) return obs;

            // Measure global ambient brightness & color bias (for Summer Itachi red genjutsu / white flash guard)
            float sumL = 0f, sumRB = 0f;
            int cnt = 0;
            int yStart = (int)(0.145f * vpH), yEnd = Math.Min(stripH - 1, (int)(0.195f * vpH));
            for (int y = yStart; y < yEnd; y += 3) {
                for (int x = (int)(0.18f * vpW); x < (int)(0.82f * vpW); x += 8) {
                    int idx = (y * vpW + x) * 4;
                    float b = bgra[idx], g = bgra[idx + 1], r = bgra[idx + 2];
                    sumL += 0.2126f * r + 0.7152f * g + 0.0722f * b;
                    sumRB += (r - (g + b) * 0.5f);
                    cnt++;
                }
            }
            if (cnt > 0) {
                obs.FrameLumaMean = sumL / cnt;
                obs.FrameRedBias = sumRB / cnt;
                if (_prevLuma >= 0f) {
                    float dL = Math.Abs(obs.FrameLumaMean - _prevLuma);
                    float dR = Math.Abs(obs.FrameRedBias - _prevRedBias);
                    obs.GlobalFlashOrTint = dL > 28f || dR > 24f || obs.FrameLumaMean > 205f;
                }
                _prevLuma = _prevLuma < 0f ? obs.FrameLumaMean : (_prevLuma * 0.80f + obs.FrameLumaMean * 0.20f);
                _prevRedBias = _prevRedBias * 0.80f + obs.FrameRedBias * 0.20f;
            }

            obs.Left = AnalyzeSide(bgra, vpW, vpH, stripH, false, prevLeftSlots);
            obs.Right = AnalyzeSide(bgra, vpW, vpH, stripH, true, prevRightSlots);
            return obs;
        }

        private SideBeanReading AnalyzeSide(byte[] bgra, int vpW, int vpH, int stripH, bool isRight, int prevMaxSlots) {
            SideBeanReading r = new SideBeanReading();
            r.MaxSlots = prevMaxSlots == 6 ? 6 : 4;
            ProbeHpBar(bgra, vpW, vpH, stripH, isRight, out r.HasHpBar, out r.HpRatio);

            // Search vertical band covering BOTH standard ninjas (~0.112) and energy-bar ninjas like Baizhan Itachi (~0.1285)
            float[] candYs = new float[] { 0.108f, 0.113f, 0.118f, 0.124f, 0.129f, 0.133f };
            float bestRowScore = -1e9f;
            float bestY = 0.113f;
            SlotEval[] bestEvals = null;

            for (int ci = 0; ci < candYs.Length; ci++) {
                float ry = candYs[ci];
                SlotEval[] evals = new SlotEval[6];
                float rowScore = 0f;
                for (int k = 0; k < 6; k++) {
                    float rx = BaseInnerX + k * SlotPitchX;
                    if (isRight) rx = 1.0f - rx;
                    evals[k] = EvaluateSlot(bgra, vpW, vpH, stripH, rx, ry, isRight);
                    if (k < 4) {
                        // A true bean row has EITHER crisp lit diamond OR crisp dark empty diamond core!
                        rowScore += evals[k].SlotQuality;
                    }
                }
                // Slight prior preference for standard row ~0.113 unless energy-bar row clearly wins
                if (ry > 0.121f) rowScore -= 8f;
                if (rowScore > bestRowScore) {
                    bestRowScore = rowScore;
                    bestY = ry;
                    bestEvals = evals;
                }
            }

            r.RowY = bestY;
            if (bestEvals == null) return r;

            // Determine 6-slot ninja evidence WITHOUT getting fooled by Ten-Tails Obito flare or dark-blue dojo walls!
            bool s4Empty = bestEvals[4].IsDarkDiamondSlot && bestEvals[4].HasCyanEmptyRim;
            bool s5Empty = bestEvals[5].IsDarkDiamondSlot && bestEvals[5].HasCyanEmptyRim;
            bool emptyColorsMatch = s4Empty && s5Empty
                && Math.Abs(bestEvals[4].CoreB - bestEvals[5].CoreB) <= 24f
                && Math.Abs(bestEvals[4].CoreG - bestEvals[5].CoreG) <= 18f;
            bool s4FullLit = bestEvals[4].IsStrictSixLit;
            bool s5FullLit = bestEvals[5].IsStrictSixLit;
            bool allFirstFourLit = bestEvals[0].IsLit && bestEvals[1].IsLit && bestEvals[2].IsLit && bestEvals[3].IsLit;
            // True 6-bean ninja has EITHER:
            //   (a) Both slot 4 & 5 clearly showing matching dark-blue empty diamond cores WITH bright cyan diamond rims
            //   (b) Slot 4 lit + Slot 5 cyan-rimmed empty diamond slot (5 beans)
            //   (c) Both slot 4 & 5 crisp full vertical diamonds (6 beans full)
            bool sixEvidence = emptyColorsMatch
                            || (allFirstFourLit && s4FullLit && (s5FullLit || s5Empty));
            r.HasSixSlotEvidence = sixEvidence;
            if (r.HasSixSlotEvidence) r.MaxSlots = 6;

            int slotsToUse = r.MaxSlots;
            // Enforce strict monotonicity: lit beans must occupy 0..count-1 continuously!
            int litCount = 0;
            bool seenEmpty = false;
            bool monotonic = true;
            float sumR = 0f, sumG = 0f, sumB = 0f;

            int darkMask = 0;
            for (int k = 0; k < slotsToUse; k++) {
                if (bestEvals[k].IsGenDarkEmpty) darkMask |= (1 << k);
                bool lit = (k < 4) ? bestEvals[k].IsLit : bestEvals[k].IsStrictSixLit;
                if (lit) {
                    if (seenEmpty) { monotonic = false; break; }
                    litCount++;
                    sumR += bestEvals[k].CoreR;
                    sumG += bestEvals[k].CoreG;
                    sumB += bestEvals[k].CoreB;
                } else {
                    seenEmpty = true;
                }
            }

            r.DarkEmptyMask = darkMask;
            r.Valid = monotonic && (r.HasHpBar || bestRowScore > 25f);
            r.Count = litCount;
            if (litCount > 0) {
                float mr = sumR / litCount, mg = sumG / litCount, mb = sumB / litCount;
                if (mb > 180f && mr > 165f && mg < 175f) r.ColorKind = 3;      // purple (Ten-Tails Obito)
                else if (mr > 200f && mg > 132f && mb < 135f) r.ColorKind = 1; // gold (4-bean full)
                else if (mr > 200f && mg <= 132f && mb < 120f) r.ColorKind = 2;// red-orange (6-bean 4..6)
                else r.ColorKind = 0;                                          // blue (1..3 or Momoshiki)
            }
            return r;
        }

        private struct SlotEval {
            public bool IsLit;
            public bool IsStrictSixLit;
            public bool IsDarkDiamondSlot;
            public bool IsGenDarkEmpty;
            public bool HasCyanEmptyRim;
            public bool IsHorizontalFlare;
            public float SlotQuality;
            public float CoreR, CoreG, CoreB;
        }

        private static SlotEval EvaluateSlot(byte[] bgra, int vpW, int vpH, int stripH, float rx, float ry, bool isRight) {
            SlotEval e = new SlotEval();
            int cx = (int)Math.Round(rx * vpW);
            int cy = (int)Math.Round(ry * vpH);
            int rcx = Math.Max(2, (int)Math.Round(0.0026f * vpW));
            int rcy = Math.Max(2, (int)Math.Round(0.0046f * vpH));
            if (cx - rcx < 4 || cx + rcx >= vpW - 4 || cy - rcy < 4 || cy + rcy >= stripH - 4) return e;

            // Core stats (median-like robust average + p80 peak V)
            float sumR = 0f, sumG = 0f, sumB = 0f, sumV = 0f, sumL = 0f;
            int brightPx = 0, darkPx = 0, cnt = 0;
            for (int y = cy - rcy; y <= cy + rcy; y++) {
                int row = y * vpW;
                for (int x = cx - rcx; x <= cx + rcx; x++) {
                    int idx = (row + x) * 4;
                    float b = bgra[idx], g = bgra[idx + 1], r = bgra[idx + 2];
                    float v = Math.Max(r, Math.Max(g, b));
                    float l = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                    sumR += r; sumG += g; sumB += b; sumV += v; sumL += l;
                    if (v >= 182f) brightPx++;
                    if (l <= 76f) darkPx++;
                    cnt++;
                }
            }
            if (cnt == 0) return e;
            e.CoreR = sumR / cnt;
            e.CoreG = sumG / cnt;
            e.CoreB = sumB / cnt;
            float coreV = sumV / cnt;
            float coreL = sumL / cnt;

            // Sample vertical diamond body (dy = +/- 0.009*H) vs far above/below (dy = +/- 0.017*H)
            // and horizontal inter-slot valley (dx = +/- 0.0078*W)
            int dyMid = Math.Max(2, (int)Math.Round(0.0085f * vpH));
            int dyFar = Math.Max(4, (int)Math.Round(0.0175f * vpH));
            int dxMid = Math.Max(3, (int)Math.Round(0.0078f * vpW));
            float midV = 0.5f * (SampleV(bgra, vpW, stripH, cx, cy - dyMid) + SampleV(bgra, vpW, stripH, cx, cy + dyMid));
            float farV = 0.5f * (SampleV(bgra, vpW, stripH, cx, cy - dyFar) + SampleV(bgra, vpW, stripH, cx, cy + dyFar));
            float sideV = 0.5f * (SampleV(bgra, vpW, stripH, cx - dxMid, cy) + SampleV(bgra, vpW, stripH, cx + dxMid, cy));
            float outerSideV = SampleV(bgra, vpW, stripH, isRight ? (cx - dxMid) : (cx + dxMid), cy);

            // Detect horizontal full-bean flare (e.g. Ten-Tails Obito purple beam shooting outward past slot 3):
            // A horizontal flare is bright horizontally across inter-slot gap (sideV high) while collapsing vertically (midV << coreV)
            float vertBodyRatio = midV / Math.Max(1f, coreV);
            bool horizContinuum = sideV > coreV * 0.78f && outerSideV > 130f;
            e.IsHorizontalFlare = horizContinuum && (vertBodyRatio < 0.72f || (coreV - farV) < 55f);

            // Lit bean: hue-agnostic high core brightness + significant contrast above dark outer ring OR ultra-bright saturated core
            // Also handles bright full-bean golden transformation glow (where farV is temporarily raised by the gold burst!)
            float brightFrac = (float)brightPx / cnt;
            float contrastV = coreV - farV;
            float chromaCore = Math.Max(e.CoreR, Math.Max(e.CoreG, e.CoreB)) - Math.Min(e.CoreR, Math.Min(e.CoreG, e.CoreB));
            bool isSaturatedBright = coreV >= 175f && brightFrac >= 0.45f && (contrastV >= 28f || coreV >= 210f || (coreV >= 180f && chromaCore >= 70f && coreL >= 110f));
            // Also handles Momoshiki Boruto blue flame (slightly higher peak, bright blue-white core)
            float flameV = SampleV(bgra, vpW, stripH, cx, cy - dyMid);
            bool isFlameLit = (coreV >= 158f && flameV >= 180f && e.CoreB > e.CoreR + 25f);
            e.IsLit = isSaturatedBright || isFlameLit;

            // Genuine dark empty slot core: clearly dark (NOT a mid-transition bright blue/gold flash!)
            float darkFrac = (float)darkPx / cnt;
            e.IsGenDarkEmpty = !e.IsLit && coreV <= 148f && coreL <= 96f && darkFrac >= 0.35f;

            // Strict 5th/6th slot lit diamond (rejects white clouds & Ten-Tails Obito fading purple starburst tail)
            float chroma = Math.Max(e.CoreR, Math.Max(e.CoreG, e.CoreB)) - Math.Min(e.CoreR, Math.Min(e.CoreG, e.CoreB));
            e.IsStrictSixLit = e.IsLit && coreV >= 210f && midV >= 185f && vertBodyRatio >= 0.78f
                            && chroma >= 45f && ((coreV - farV) >= 25f || (coreV >= 230f && midV >= 225f));

            // Dark diamond empty slot: saturated deep royal-blue core (e.g. rgb ~ (10, 60, 100)) OR deep purple empty slot
            bool royalBlueEmpty = e.CoreB >= 78f && (e.CoreB - e.CoreR) >= 54f && (e.CoreG - e.CoreR) >= 26f && e.CoreR <= 40f && coreL <= 78f;
            bool deepPurpleEmpty = e.CoreB >= 55f && e.CoreR >= 45f && e.CoreG <= 35f && (e.CoreB - e.CoreG) >= 32f && coreL <= 55f;
            e.IsDarkDiamondSlot = !e.IsLit && darkFrac >= 0.55f && (royalBlueEmpty || deepPurpleEmpty);

            // Real empty diamond slots (6-bean s4/s5) have a distinct glowing cyan rim around the dark navy core
            // (separates genuine diamond UI sprites from flat dark-blue dojo roofs/shadows!)
            int dxRim = Math.Max(2, (int)Math.Round(0.0048f * vpW));
            int dyRim = Math.Max(3, (int)Math.Round(0.0105f * vpH));
            float rimG = 0.25f * (SampleG(bgra, vpW, stripH, cx - dxRim, cy) + SampleG(bgra, vpW, stripH, cx + dxRim, cy)
                                + SampleG(bgra, vpW, stripH, cx, cy - dyRim) + SampleG(bgra, vpW, stripH, cx, cy + dyRim));
            float rimV = 0.25f * (SampleV(bgra, vpW, stripH, cx - dxRim, cy) + SampleV(bgra, vpW, stripH, cx + dxRim, cy)
                                + SampleV(bgra, vpW, stripH, cx, cy - dyRim) + SampleV(bgra, vpW, stripH, cx, cy + dyRim));
            e.HasCyanEmptyRim = (rimG - e.CoreG) >= 16f && rimV >= 94f;

            // Row quality score: prefers crisp lit beans or crisp dark diamond empty slots
            if (e.IsLit && !e.IsHorizontalFlare) e.SlotQuality = 30f + Math.Min(30f, contrastV * 0.35f);
            else if (e.IsDarkDiamondSlot) e.SlotQuality = 18f;
            else e.SlotQuality = 0f;
            return e;
        }

        private static float SampleV(byte[] bgra, int vpW, int stripH, int x, int y) {
            if (x < 0) x = 0; if (x >= vpW) x = vpW - 1;
            if (y < 0) y = 0; if (y >= stripH) y = stripH - 1;
            int idx = (y * vpW + x) * 4;
            return Math.Max(bgra[idx + 2], Math.Max(bgra[idx + 1], bgra[idx]));
        }

        private static float SampleG(byte[] bgra, int vpW, int stripH, int x, int y) {
            if (x < 0) x = 0; if (x >= vpW) x = vpW - 1;
            if (y < 0) y = 0; if (y >= stripH) y = stripH - 1;
            return bgra[(y * vpW + x) * 4 + 1];
        }

        private static void ProbeHpBar(byte[] bgra, int vpW, int vpH, int stripH, bool isRight, out bool hasBar, out float ratio) {
            // HP bar sits at y in [0.072, 0.088], x in [0.105, 0.285] (mirrored for Right)
            int y = Math.Min(stripH - 1, (int)(0.080f * vpH));
            int xStart = (int)(0.108f * vpW), xEnd = (int)(0.278f * vpW);
            int orangeCnt = 0, darkBarCnt = 0, total = 0;
            for (int x = xStart; x < xEnd; x += 2) {
                int sx = isRight ? (vpW - 1 - x) : x;
                int idx = (y * vpW + sx) * 4;
                float b = bgra[idx], g = bgra[idx + 1], r = bgra[idx + 2];
                // Naruto Mobile HP bar fill is saturated orange-red (R>180, G in 40..135, B<65)
                if (r > 165f && g >= 30f && g <= 145f && b < 75f && (r - b) > 100f) orangeCnt++;
                else if (r < 55f && g < 45f && b < 45f) darkBarCnt++;
                total++;
            }
            float orangeFrac = total > 0 ? (float)orangeCnt / total : 0f;
            // Require genuine Naruto Mobile orange-red HP fill (pure black apps like dark IDEs must NOT fake an empty HP bar!)
            hasBar = orangeFrac >= 0.04f;
            ratio = orangeFrac;
        }
    }
}
