using System;

namespace HuoyingJishiqi {
    internal sealed class SideCooldownTracker {
        public const double CooldownDuration = 15.0;
        public const double ConfirmCompensationSec = 0.12; // ~4 frames @ 30fps

        public bool Active;
        public double ElapsedCooldown; // 0..15.0 (delta-accumulated!)
        public int StableCount = -1;
        public int CandidateCount = -1;
        public int CandidateFrames;
        public int MaxSlots = 4;
        public int ColorKind = 0;
        public double LastTriggerTime = -10.0;
        private double _lastIncreaseTime = -10.0;
        private int _droppedDarkFrames = 0;
        private int _sixSlotScore = 0;

        public double Remaining {
            get { return Active ? Math.Max(0.0, CooldownDuration - ElapsedCooldown) : 0.0; }
        }

        public void ResetRound() {
            Active = false;
            ElapsedCooldown = 0.0;
            StableCount = -1;
            CandidateCount = -1;
            CandidateFrames = 0;
            MaxSlots = 4;
            _sixSlotScore = 0;
            _lastIncreaseTime = -10.0;
            _droppedDarkFrames = 0;
        }

        public void AdvanceCooldown(double dtGame) {
            if (!Active || dtGame <= 0.0) return;
            ElapsedCooldown += dtGame;
            if (ElapsedCooldown >= CooldownDuration) {
                Active = false;
                ElapsedCooldown = 0.0;
            }
        }

        public bool ObserveBeans(SideBeanReading b, double wallTimeSec, bool globalFlashOrTint) {
            // Reversible multi-frame consensus for 6-bean ninjas (prevents 1-frame VFX/background false promotion!)
            if (b.HasSixSlotEvidence && !globalFlashOrTint) {
                _sixSlotScore = Math.Min(30, _sixSlotScore + 2);
                if (_sixSlotScore >= 18) MaxSlots = 6;
            } else if (b.Valid && !globalFlashOrTint) {
                _sixSlotScore = Math.Max(0, _sixSlotScore - 1);
                if (_sixSlotScore <= 4) MaxSlots = 4;
            }
            if (!b.Valid) return false;

            bool isDropCandidate = StableCount >= 1 && b.Count == StableCount - 1;
            // Guard against 2->4 blue-to-gold recolor flashes:
            //   1) Require slightly higher frame stability on drops (4 frames normal, 6 if just increased within 0.35s or flashing!)
            //   2) When DarkEmptyMask is populated (real image frames), require the dropped slot (StableCount-1) to be genuinely dark empty
            //      (NOT a bright blue/gold transformation burst!)
            bool recentGain = (wallTimeSec - _lastIncreaseTime) < 0.38;
            int reqFrames = globalFlashOrTint ? 6 : (isDropCandidate ? (recentGain ? 6 : 4) : 3);

            if (b.Count != CandidateCount) {
                CandidateCount = b.Count;
                CandidateFrames = 1;
                _droppedDarkFrames = 0;
                if (isDropCandidate && (b.DarkEmptyMask == -1 || (b.DarkEmptyMask & (1 << (StableCount - 1))) != 0))
                    _droppedDarkFrames = 1;
                return false;
            }
            CandidateFrames++;
            if (isDropCandidate && (b.DarkEmptyMask == -1 || (b.DarkEmptyMask & (1 << (StableCount - 1))) != 0))
                _droppedDarkFrames++;

            if (CandidateFrames < reqFrames || b.Count == StableCount) return false;

            int prev = StableCount;
            if (b.Count > prev && prev >= 0) _lastIncreaseTime = wallTimeSec;
            StableCount = b.Count;
            ColorKind = b.ColorKind;

            // Trigger substitution cooldown ONLY on confirmed N -> N-1 where the dropped slot actually went dark empty!
            bool droppedSlotConfirmedDark = (b.DarkEmptyMask == -1) || (_droppedDarkFrames >= 3);
            if (prev >= 1 && b.Count == prev - 1 && droppedSlotConfirmedDark
                && (wallTimeSec - LastTriggerTime) >= 0.85) {
                Active = true;
                ElapsedCooldown = ConfirmCompensationSec;
                LastTriggerTime = wallTimeSec;
                return true;
            }
            return false;
        }
    }

    // Master delta-accumulating game-clock + dual-side substitution engine.
    internal sealed class SubstitutionEngine {
        public readonly SideCooldownTracker Left = new SideCooldownTracker();
        public readonly SideCooldownTracker Right = new SideCooldownTracker();

        public bool InBattle { get; private set; }
        public bool UsingWallClockFallback { get; private set; }
        public bool IsTimeStopped { get; private set; }
        public bool IsDualNinjaReviveWalk { get; private set; }
        public double LastClockSeconds { get { return _clockAnchorSec; } }

        private double _clockAnchorSec = -1.0;
        private double _lastClockSeenWall = -100.0;
        private double _lastClockTickWall = -100.0;
        private double _intraSecondAccum = 0.0;
        private double _lastWallSec = -1.0;
        private int _lastRoundHash = 0;
        private int _roundChangeConfirmFrames = 0;
        private int _pendingRoundHash = 0;
        private int _hudMissingFrames = 0;
        private int _hudPresentFrames = 0;
        private bool _wasInTransition = false;
        private bool _everSawClockInBattle = false;
        private double _revivePauseStartWall = -100.0;
        private double _clockCandidateVal = -1.0;
        private int _clockCandidateFrames = 0;

        public void ResetAll() {
            Left.ResetRound();
            Right.ResetRound();
            InBattle = false;
            UsingWallClockFallback = false;
            IsTimeStopped = false;
            IsDualNinjaReviveWalk = false;
            _clockAnchorSec = -1.0;
            _intraSecondAccum = 0.0;
            _lastRoundHash = 0;
            _hudMissingFrames = 0;
            _hudPresentFrames = 0;
            _wasInTransition = false;
            _everSawClockInBattle = false;
        }

        public bool Update(FrameHudObservation hud, ClockReading clock, double wallSec, out bool roundResetOccurred) {
            roundResetOccurred = false;
            double dt = (_lastWallSec < 0.0) ? 0.033 : Math.Max(0.0, Math.Min(0.25, wallSec - _lastWallSec));
            _lastWallSec = wallSec;

            bool anyHud = hud.Left.HasHpBar || hud.Right.HasHpBar || clock.Valid || clock.HasRoundBanner;
            if (!anyHud) {
                _hudMissingFrames++;
                _hudPresentFrames = 0;
                if (_hudMissingFrames >= 120) { // ~4.0s completely out of battle -> real transition / lobby
                    _wasInTransition = true;
                    if (_hudMissingFrames >= 240) {
                        InBattle = false;
                        Left.ResetRound();
                        Right.ResetRound();
                        _clockAnchorSec = -1.0;
                        _everSawClockInBattle = false;
                    }
                }
                // During brief ultimate black screen (< 4s), freeze cooldown cleanly (do NOT reset!)
                if (InBattle && !UsingWallClockFallback && !IsDualNinjaReviveWalk) {
                    IsTimeStopped = true;
                } else if (InBattle && (UsingWallClockFallback || IsDualNinjaReviveWalk)) {
                    AdvanceBoth(dt);
                }
                return false;
            }

            _hudPresentFrames++;
            bool returningFromLongGap = _wasInTransition && _hudPresentFrames >= 3;
            if (_hudPresentFrames >= 3) {
                _hudMissingFrames = 0;
                InBattle = true;
            }

            // Detect real round banner digit change ("第1回" -> "第2回" -> "第3回")
            bool roundBannerChanged = false;
            if (clock.HasRoundBanner && clock.RoundBannerHash != 0) {
                if (_lastRoundHash == 0) {
                    _lastRoundHash = clock.RoundBannerHash;
                } else if (clock.RoundBannerHash != _lastRoundHash) {
                    if (clock.RoundBannerHash == _pendingRoundHash) _roundChangeConfirmFrames++;
                    else { _pendingRoundHash = clock.RoundBannerHash; _roundChangeConfirmFrames = 1; }
                    if (_roundChangeConfirmFrames >= 5) {
                        _lastRoundHash = clock.RoundBannerHash;
                        _roundChangeConfirmFrames = 0;
                        roundBannerChanged = true;
                    }
                } else {
                    _roundChangeConfirmFrames = 0;
                }
            }

            // Stabilize clock readings (2-frame agreement filters 1-frame VFX misreads)
            bool stableClock = false;
            double clkVal = -1.0;
            if (clock.Valid) {
                _lastClockSeenWall = wallSec;
                _everSawClockInBattle = true;
                UsingWallClockFallback = false;
                if (clock.IsDecimal) {
                    // Decimal clock updates rapidly; accept if close to previous or 2-frame stable
                    if (_clockAnchorSec < 0 || (_clockAnchorSec - clock.Seconds >= -0.05 && _clockAnchorSec - clock.Seconds <= 2.5)) {
                        stableClock = true; clkVal = clock.Seconds;
                    } else if (Math.Abs(clock.Seconds - _clockCandidateVal) <= 0.15) {
                        _clockCandidateFrames++;
                        if (_clockCandidateFrames >= 2) { stableClock = true; clkVal = clock.Seconds; }
                    } else { _clockCandidateVal = clock.Seconds; _clockCandidateFrames = 1; }
                } else {
                    if (Math.Abs(clock.Seconds - _clockCandidateVal) < 0.01) _clockCandidateFrames++;
                    else { _clockCandidateVal = clock.Seconds; _clockCandidateFrames = 1; }
                    if (_clockCandidateFrames >= 2 || (_clockAnchorSec >= 0 && Math.Abs((_clockAnchorSec - clock.Seconds) - 1.0) < 0.01)) {
                        stableClock = true; clkVal = clock.Seconds;
                    }
                }
            } else if (InBattle) {
                // Training ground / no-clock mode fallback: HP bars continuously visible, no clock for > 2.5s
                bool bothHp = hud.Left.HasHpBar || hud.Right.HasHpBar;
                if (bothHp && (!_everSawClockInBattle ? (_hudPresentFrames >= 45) : (wallSec - _lastClockSeenWall >= 6.0))) {
                    UsingWallClockFallback = true;
                    IsTimeStopped = false;
                }
            }

            // Round reset check: long transition back to 60s OR round banner changed with high clock
            if (returningFromLongGap && (!stableClock || clkVal >= 58.0)) {
                TriggerRoundReset(ref roundResetOccurred);
                _wasInTransition = false;
            } else if (roundBannerChanged && (!stableClock || clkVal >= 56.0)) {
                TriggerRoundReset(ref roundResetOccurred);
                _wasInTransition = false;
            } else if (_hudPresentFrames >= 10) {
                _wasInTransition = false;
            }

            // Clock advancement (Delta-Accumulating Engine)
            if (UsingWallClockFallback) {
                IsTimeStopped = false;
                IsDualNinjaReviveWalk = false;
                AdvanceBoth(dt);
            } else if (stableClock) {
                if (_clockAnchorSec < 0.0) {
                    _clockAnchorSec = clkVal;
                    _lastClockTickWall = wallSec;
                    _intraSecondAccum = 0.0;
                    IsTimeStopped = false;
                } else {
                    double delta = _clockAnchorSec - clkVal; // positive when time counts down
                    if (delta > 0.005 && delta <= 8.0) {
                        // Normal downward tick OR Gap Reconciliation after Summer Itachi occlusion!
                        IsDualNinjaReviveWalk = false;
                        IsTimeStopped = false;
                        double catchUp = Math.Max(0.0, delta - _intraSecondAccum);
                        AdvanceBoth(catchUp);
                        _clockAnchorSec = clkVal;
                        _intraSecondAccum = 0.0;
                        _lastClockTickWall = wallSec;
                    } else if (delta < -0.8) {
                        // Clock jumped UPWARD! Classify: New Round (60s) vs Dual-Ninja Revive (+30s) vs Time-Rewind Scroll
                        double jump = -delta;
                        if (clkVal >= 59.0 && (_wasInTransition || roundBannerChanged || jump >= 38.0)) {
                            TriggerRoundReset(ref roundResetOccurred);
                            _clockAnchorSec = clkVal;
                            _intraSecondAccum = 0.0;
                            _lastClockTickWall = wallSec;
                        } else if (jump >= 15.0 && jump <= 36.0) {
                            // Dual-ninja death/revive (+30s): clock pauses during revive animation while CD keeps ticking!
                            _clockAnchorSec = clkVal;
                            _intraSecondAccum = 0.0;
                            _lastClockTickWall = wallSec;
                            IsDualNinjaReviveWalk = true;
                            _revivePauseStartWall = wallSec;
                            IsTimeStopped = false;
                            AdvanceBoth(dt);
                        } else {
                            // Time-rewind secret scroll (时空回溯): re-anchor seamlessly without rewinding or resetting CD
                            _clockAnchorSec = clkVal;
                            _intraSecondAccum = 0.0;
                            _lastClockTickWall = wallSec;
                            IsTimeStopped = false;
                        }
                    } else {
                        // Same clock reading: smooth intra-second interpolation, auto-freeze on time-stop,
                        // OR keep ticking 1.0x during Dual-Ninja Revive pause!
                        if (IsDualNinjaReviveWalk) {
                            if (wallSec - _revivePauseStartWall <= 10.0) {
                                IsTimeStopped = false;
                                AdvanceBoth(dt);
                            } else {
                                IsDualNinjaReviveWalk = false;
                                IsTimeStopped = true;
                            }
                        } else if (clock.IsDecimal) {
                            if (wallSec - _lastClockTickWall >= 0.35) IsTimeStopped = true;
                        } else {
                            double sinceTick = wallSec - _lastClockTickWall;
                            if (sinceTick < 1.15 && _intraSecondAccum < 0.96) {
                                double step = Math.Min(dt, 0.96 - _intraSecondAccum);
                                _intraSecondAccum += step;
                                AdvanceBoth(step);
                                IsTimeStopped = false;
                            } else if (sinceTick >= 1.15) {
                                IsTimeStopped = true;
                            }
                        }
                    }
                }
            } else {
                // Clock temporarily occluded (ultimate black screen OR Summer Itachi full-screen VFX)
                if (IsDualNinjaReviveWalk && (wallSec - _revivePauseStartWall <= 10.0)) {
                    IsTimeStopped = false;
                    AdvanceBoth(dt);
                } else if (wallSec - _lastClockSeenWall >= 0.35) {
                    IsTimeStopped = true;
                }
            }

            // Observe beans on BOTH sides in parallel!
            bool trigL = Left.ObserveBeans(hud.Left, wallSec, hud.GlobalFlashOrTint);
            bool trigR = Right.ObserveBeans(hud.Right, wallSec, hud.GlobalFlashOrTint);
            return trigL || trigR;
        }

        private void AdvanceBoth(double dt) {
            Left.AdvanceCooldown(dt);
            Right.AdvanceCooldown(dt);
        }

        private void TriggerRoundReset(ref bool flag) {
            Left.ResetRound();
            Right.ResetRound();
            IsTimeStopped = false;
            IsDualNinjaReviveWalk = false;
            _intraSecondAccum = 0.0;
            flag = true;
        }
    }
}
