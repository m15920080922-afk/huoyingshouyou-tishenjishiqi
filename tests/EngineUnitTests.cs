using System;

namespace HuoyingJishiqi {
    internal static class EngineUnitTests {
        private static int _fails = 0;

        private static int Main() {
            Console.WriteLine("=== huoyingjishiqi Standalone Unit Tests ===");
            TestDigitTemplatesSanity();
            TestStateMachine();
            Console.WriteLine("TOTAL_FAILS=" + _fails);
            return _fails == 0 ? 0 : 1;
        }

        private static void Check(bool cond, string msg) {
            if (cond) Console.WriteLine("  [PASS] " + msg);
            else { Console.WriteLine("  [FAIL] " + msg); _fails++; }
        }

        private static void TestDigitTemplatesSanity() {
            Check(DigitTemplates.Data != null && DigitTemplates.Data.Length == 10, "All 10 game digit templates (0-9) embedded");
            bool allUnit = true;
            for (int d = 0; d < 10; d++) {
                float[] v = DigitTemplates.Data[d];
                if (v == null || v.Length != DigitTemplates.W * DigitTemplates.H) { allUnit = false; break; }
                float norm = 0f;
                for (int i = 0; i < v.Length; i++) norm += v[i] * v[i];
                if (Math.Abs(norm - 1.0f) > 0.02f) allUnit = false;
            }
            Check(allUnit, "All 10 digit templates are zero-mean unit-norm vectors");
        }

        private static FrameHudObservation MakeHud(int leftCount, int rightCount, bool hasHp, bool flash) {
            FrameHudObservation o = new FrameHudObservation();
            o.GlobalFlashOrTint = flash;
            o.Left = new SideBeanReading { Valid = true, Count = leftCount, MaxSlots = 4, HasHpBar = hasHp, DarkEmptyMask = -1 };
            o.Right = new SideBeanReading { Valid = true, Count = rightCount, MaxSlots = 4, HasHpBar = hasHp, DarkEmptyMask = -1 };
            return o;
        }

        private static ClockReading MakeClk(double sec, bool valid, bool dec, int roundHash) {
            return new ClockReading { Valid = valid, Seconds = sec, IsDecimal = dec, Confidence = valid ? 0.9f : 0f, HasRoundBanner = roundHash != 0, RoundBannerHash = roundHash };
        }

        private static void TestStateMachine() {
            SubstitutionEngine eng = new SubstitutionEngine();
            double t = 0.0; bool rr;
            for (int i = 0; i < 5; i++) { t += 0.033; eng.Update(MakeHud(4, 4, true, false), MakeClk(50, true, false, 111), t, out rr); }
            bool trig = false;
            for (int i = 0; i < 5; i++) { t += 0.033; if (eng.Update(MakeHud(3, 4, true, false), MakeClk(50, true, false, 111), t, out rr)) trig = true; }
            Check(trig && eng.Left.Active && eng.Left.Remaining < 14.95 && eng.Left.Remaining > 14.65, "4->3 full-bean drop triggers compensated 15s CD");

            for (int s = 49; s >= 48; s--) {
                for (int k = 0; k < 30; k++) { t += 0.0333; eng.Update(MakeHud(3, 4, true, false), MakeClk(s + 1, true, false, 111), t, out rr); }
                t += 0.0333; eng.Update(MakeHud(3, 4, true, false), MakeClk(s, true, false, 111), t, out rr);
            }
            double remAfter2s = eng.Left.Remaining;
            Check(Math.Abs(remAfter2s - 12.91) < 0.25, "Normal clock ticks synchronize remaining CD accurately");

            // Ultimate black screen / true time-stop freezes CD without resetting
            for (int k = 0; k < 96; k++) { t += 0.0333; eng.Update(MakeHud(3, 4, false, false), MakeClk(0, false, false, 0), t, out rr); }
            Check(eng.IsTimeStopped && eng.Left.Active, "Ultimate black screen freezes CD without resetting");
            for (int k = 0; k < 3; k++) { t += 0.0333; eng.Update(MakeHud(3, 4, true, false), MakeClk(48, true, false, 111), t, out rr); }
            Check(Math.Abs(eng.Left.Remaining - remAfter2s) < 0.25, "True time-stop preserves exact remaining CD");

            // Full-screen VFX occlusion gap reconciliation (e.g. Summer Itachi genjutsu)
            for (int k = 0; k < 75; k++) { t += 0.0333; eng.Update(MakeHud(3, 4, true, true), MakeClk(0, false, false, 111), t, out rr); }
            for (int k = 0; k < 3; k++) { t += 0.0333; eng.Update(MakeHud(3, 4, true, false), MakeClk(45, true, false, 111), t, out rr); }
            Check(Math.Abs(eng.Left.Remaining - (remAfter2s - 3.0)) < 0.30, "Full-screen occlusion gap reconciliation catches up elapsed 3.0s");

            // Dual-ninja +30s revive animation continues ticking CD while top clock pauses
            SubstitutionEngine e2 = new SubstitutionEngine();
            double t2 = 0.0;
            for (int i = 0; i < 4; i++) { t2 += 0.033; e2.Update(MakeHud(4, 4, true, false), MakeClk(24, true, false, 222), t2, out rr); }
            for (int i = 0; i < 5; i++) { t2 += 0.033; e2.Update(MakeHud(3, 4, true, false), MakeClk(24, true, false, 222), t2, out rr); }
            double beforeRev = e2.Left.Remaining;
            for (int k = 0; k < 90; k++) { t2 += 0.0333; e2.Update(MakeHud(3, 4, true, false), MakeClk(54, true, false, 222), t2, out rr); }
            Check(e2.IsDualNinjaReviveWalk && Math.Abs((beforeRev - e2.Left.Remaining) - 3.0) < 0.25, "Dual-ninja +30s revive pause continues ticking CD ~3.0s");

            // Time-rewind secret scroll re-anchors without rewinding or resetting CD
            double beforeRewind = e2.Left.Remaining;
            for (int k = 0; k < 4; k++) { t2 += 0.0333; e2.Update(MakeHud(3, 4, true, false), MakeClk(58, true, false, 222), t2, out rr); }
            Check(e2.Left.Active && e2.Left.Remaining <= beforeRewind + 0.05, "Time-rewind scroll re-anchors cleanly without rewinding CD");

            // Last 10s decimal clock (0.01s resolution)
            SubstitutionEngine e3 = new SubstitutionEngine();
            double t3 = 0.0;
            for (int i = 0; i < 4; i++) { t3 += 0.033; e3.Update(MakeHud(4, 4, true, false), MakeClk(9.80, true, true, 333), t3, out rr); }
            for (int i = 0; i < 5; i++) { t3 += 0.033; e3.Update(MakeHud(3, 4, true, false), MakeClk(9.80, true, true, 333), t3, out rr); }
            double remDec0 = e3.Left.Remaining;
            for (int k = 1; k <= 10; k++) { t3 += 0.1; e3.Update(MakeHud(3, 4, true, false), MakeClk(9.80 - k * 0.1, true, true, 333), t3, out rr); }
            Check(Math.Abs((remDec0 - e3.Left.Remaining) - 1.0) < 0.05, "Last 10s decimal clock ticks with 0.01s accuracy");

            // Training ground (no top clock) auto-fallback to wall clock
            SubstitutionEngine e4 = new SubstitutionEngine();
            double t4 = 0.0;
            for (int i = 0; i < 50; i++) { t4 += 0.0333; e4.Update(MakeHud(4, 4, true, false), MakeClk(0, false, false, 0), t4, out rr); }
            for (int i = 0; i < 5; i++) { t4 += 0.0333; e4.Update(MakeHud(3, 4, true, false), MakeClk(0, false, false, 0), t4, out rr); }
            for (int i = 0; i < 60; i++) { t4 += 0.0333; e4.Update(MakeHud(3, 4, true, false), MakeClk(0, false, false, 0), t4, out rr); }
            Check(e4.UsingWallClockFallback && e4.Left.Active && Math.Abs(e4.Left.Remaining - 12.9) < 0.3, "Training ground auto-falls back to wall clock");

            // True round transition resets old ninja CD
            for (int k = 0; k < 6; k++) { t2 += 0.0333; e2.Update(MakeHud(4, 4, true, false), MakeClk(60, true, false, 999), t2, out rr); }
            Check(!e2.Left.Active, "True round transition resets old ninja CD");

            // Reversible 6-bean consensus & 2->4 gold transition protection & 0-bean state
            SideCooldownTracker tr6 = new SideCooldownTracker();
            SideBeanReading fakeSix = new SideBeanReading { Valid = true, Count = 4, MaxSlots = 6, HasSixSlotEvidence = true, HasHpBar = true, DarkEmptyMask = -1 };
            SideBeanReading cleanFour = new SideBeanReading { Valid = true, Count = 4, MaxSlots = 4, HasSixSlotEvidence = false, HasHpBar = true, DarkEmptyMask = -1 };
            for (int k = 0; k < 4; k++) tr6.ObserveBeans(fakeSix, k * 0.033, false);
            Check(tr6.MaxSlots == 4, "Brief 4-frame false 6-slot noise does NOT latch 6-bean mode");
            for (int k = 4; k < 16; k++) tr6.ObserveBeans(fakeSix, k * 0.033, false);
            Check(tr6.MaxSlots == 6, "Sustained 6-bean evidence promotes cleanly to 6-bean mode");
            for (int k = 16; k < 50; k++) tr6.ObserveBeans(cleanFour, k * 0.033, false);
            Check(tr6.MaxSlots == 4, "Reversible consensus auto-reverts to 4-bean mode");

            SideCooldownTracker tr24 = new SideCooldownTracker();
            double tt = 0.0;
            SideBeanReading b2 = new SideBeanReading { Valid = true, Count = 2, MaxSlots = 4, ColorKind = 0, HasHpBar = true, DarkEmptyMask = (1 << 2) | (1 << 3) };
            SideBeanReading b4 = new SideBeanReading { Valid = true, Count = 4, MaxSlots = 4, ColorKind = 1, HasHpBar = true, DarkEmptyMask = 0 };
            SideBeanReading b3GlowDip = new SideBeanReading { Valid = true, Count = 3, MaxSlots = 4, ColorKind = 1, HasHpBar = true, DarkEmptyMask = 0 };
            for (int k = 0; k < 5; k++) { tt += 0.033; tr24.ObserveBeans(b2, tt, false); }
            for (int k = 0; k < 4; k++) { tt += 0.033; tr24.ObserveBeans(b4, tt, false); }
            for (int k = 0; k < 6; k++) { tt += 0.033; tr24.ObserveBeans(b3GlowDip, tt, false); }
            for (int k = 0; k < 4; k++) { tt += 0.033; tr24.ObserveBeans(b4, tt, false); }
            Check(!tr24.Active && tr24.StableCount == 4, "2->4 blue-to-gold glow dip does NOT false-trigger substitution");

            tt += 0.5;
            SideBeanReading b3RealDark = new SideBeanReading { Valid = true, Count = 3, MaxSlots = 4, ColorKind = 0, HasHpBar = true, DarkEmptyMask = (1 << 3) };
            for (int k = 0; k < 5; k++) { tt += 0.033; tr24.ObserveBeans(b3RealDark, tt, false); }
            Check(tr24.Active && tr24.StableCount == 3, "Real 4->3 substitution with dark empty slot triggers 15s CD");

            SideCooldownTracker tr0 = new SideCooldownTracker();
            double t0 = 0.0;
            SideBeanReading b0 = new SideBeanReading { Valid = true, Count = 0, MaxSlots = 4, HasHpBar = true, DarkEmptyMask = 0x0F };
            for (int k = 0; k < 4; k++) { t0 += 0.033; tr0.ObserveBeans(b4, t0, false); }
            for (int k = 0; k < 5; k++) { t0 += 0.033; tr0.ObserveBeans(b0, t0, false); }
            Check(!tr0.Active && tr0.StableCount == 0, "4->0 ultimate leaves 0 beans inactive (NoBeans state)");
        }
    }
}
