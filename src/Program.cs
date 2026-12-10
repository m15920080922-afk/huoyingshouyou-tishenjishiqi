using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace HuoyingTimer {
    internal static class Program {
        private const int HotkeySwapSide = 3101;   // F8
        private const int HotkeyEditMode = 3102;   // F9
        private const int HotkeyToggleVis = 3103;  // F10

        private const int MaxPillLogicalW = 240;
        private const int MaxPillLogicalH = 56;

        private static IntPtr _hwnd;
        private static GlassRenderer _renderer;
        private static HudOverlayPainter _painter;
        private static MuMuTracker _mumu;
        private static BeanDetector _beans;
        private static ClockReader _clock;
        private static SideIdentifier _sideId;
        private static SubstitutionEngine _engine;
        private static UserSettings _settings;
        private static GlassStyle _style;
        private static TrayHelper _tray;
        private static EventWaitHandle _wakeEvent;
        private static double _forceShowUntilSec = 6.0;
        private static Win32.WndProc _wndProcKeepAlive;

        private static bool _running = true;
        private static bool _userHidden = false;
        private static bool _windowShown = true;
        private static bool _clickThrough = false;
        private static bool _dragging = false;
        private static Win32.POINT _dragStartCursor;
        private static int _dragStartWinX, _dragStartWinY;
        private static int _winX = 600, _winY = 40, _winW = 308, _winH = 124;
        private static float _dpiScale = 1f;

        private static float _curPillW = 136f, _curPillH = 34f;
        private static IslandVisualModel _lastVm;
        private static double _lastRenderNowSec;
        private static byte[] _topStripBuf;
        private static byte[] _arenaBuf;
        private static int _lastTopW, _lastTopH, _lastStripH;
        private static string _lastHudKey = "";
        private static EmulatorState _lastEmu;

        [STAThread]
        public static void Main(string[] args) {
            string snapOut = null, snapBg = null, snapDemo = null;
            float snapScale = -1f, snapOp = -1f;
            for (int i = 0; i < args.Length; i++) {
                if (args[i] == "--snapshot" && i + 1 < args.Length) snapOut = args[++i];
                else if (args[i] == "--bg" && i + 1 < args.Length) snapBg = args[++i];
                else if (args[i] == "--demo" && i + 1 < args.Length) snapDemo = args[++i];
                else if (args[i] == "--scale" && i + 1 < args.Length) float.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out snapScale);
                else if (args[i] == "--glass-opacity" && i + 1 < args.Length) float.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out snapOp);
            }

            try { Win32Ext.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }

            // Single-instance guard (skip for offline --snapshot verification runs)
            Mutex singleMutex = null;
            if (string.IsNullOrEmpty(snapOut)) {
                bool createdNew;
                singleMutex = new Mutex(true, "Local\\HuoyingLiquidTimer_SingleInstance", out createdNew);
                if (!createdNew) {
                    try {
                        EventWaitHandle ev = EventWaitHandle.OpenExisting("Local\\HuoyingLiquidTimer_WakeEvent");
                        ev.Set();
                        ev.Close();
                    } catch { }
                    singleMutex.Close();
                    return;
                }
                _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\HuoyingLiquidTimer_WakeEvent");
            }

            _settings = SettingsStore.Load();
            if (snapScale > 0.5f) _settings.ScaleFactor = snapScale;
            if (snapOp > 0.1f) _settings.GlassOpacity = snapOp;
            _clickThrough = _settings.ClickThrough;
            _style = GlassStyle.Preset(_settings.PresetId);
            _renderer = new GlassRenderer();
            _painter = new HudOverlayPainter();
            _mumu = new MuMuTracker();
            _beans = new BeanDetector();
            _clock = new ClockReader();
            _sideId = new SideIdentifier();
            if (_settings.NickPatch != null) _sideId.SetNickPatchRaw(_settings.NickPatch);
            _engine = new SubstitutionEngine();

            try {
                CreateOverlayWindow();
                _renderer.Initialize(_hwnd, _winW, _winH);
                RegisterHotkeys();

                if (!string.IsNullOrEmpty(snapOut)) {
                    RunSnapshotDemo(snapOut, snapBg, snapDemo);
                    return;
                }

                _tray = new TrayHelper(
                    delegate {
                        _userHidden = false;
                        _forceShowUntilSec = 1e9;
                        if (_clickThrough) { _clickThrough = false; _settings.ClickThrough = false; SetClickThrough(false); SettingsStore.Save(_settings); }
                        SetOverlayVisible(true);
                        _forceShowUntilSec = _lastRenderNowSec + 6.0;
                    },
                    delegate { ShowContextMenu(); },
                    delegate { _running = false; Win32Ext.PostQuitMessage(0); }
                );
                _tray.ShowStartupTip("已启动！左键拖拽灵动岛，右键调大小和透明度。");
                WriteRuntimeDiag(0.0, 0);

                RunMainLoop();
            } catch (Exception ex) {
                try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "error.log"), ex.ToString()); } catch { }
                if (string.IsNullOrEmpty(snapOut))
                    System.Windows.Forms.MessageBox.Show(ex.ToString(), "HuoyingTimer Error");
                Environment.ExitCode = 1;
            } finally {
                if (_tray != null) { _tray.Dispose(); _tray = null; }
                if (_wakeEvent != null) { _wakeEvent.Close(); _wakeEvent = null; }
                if (singleMutex != null) { try { singleMutex.ReleaseMutex(); singleMutex.Close(); } catch { } }
                if (_hwnd != IntPtr.Zero) {
                    Win32Ext.UnregisterHotKey(_hwnd, HotkeySwapSide);
                    Win32Ext.UnregisterHotKey(_hwnd, HotkeyEditMode);
                    Win32Ext.UnregisterHotKey(_hwnd, HotkeyToggleVis);
                }
                if (_painter != null) _painter.Dispose();
                if (_renderer != null) _renderer.Dispose();
                if (_hwnd != IntPtr.Zero) Win32Ext.DestroyWindow(_hwnd);
            }
        }

        private static void CreateOverlayWindow() {
            IntPtr hInst = Win32Ext.GetModuleHandleW(null);
            _wndProcKeepAlive = WndProc;
            Win32.WNDCLASSEX wc = new Win32.WNDCLASSEX {
                cbSize = (uint)Marshal.SizeOf(typeof(Win32.WNDCLASSEX)),
                lpfnWndProc = _wndProcKeepAlive,
                hInstance = hInst,
                hCursor = Win32Ext.LoadCursorW(IntPtr.Zero, (IntPtr)Win32.IDC_ARROW),
                lpszClassName = "HuoyingLiquidIslandClass"
            };
            Win32Ext.RegisterClassExW(ref wc);

            uint ex = Win32.WS_EX_TOPMOST | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE
                    | Win32.WS_EX_NOREDIRECTIONBITMAP | (_clickThrough ? Win32.WS_EX_TRANSPARENT : 0u);
            _hwnd = Win32Ext.CreateWindowExW(ex, wc.lpszClassName, "火影替身灵动岛",
                Win32.WS_POPUP | Win32.WS_VISIBLE, _winX, _winY, _winW, _winH,
                IntPtr.Zero, IntPtr.Zero, hInst, IntPtr.Zero);
            if (_hwnd == IntPtr.Zero) throw new Exception("CreateWindowExW failed");

            Win32Ext.SetWindowDisplayAffinity(_hwnd, Win32.WDA_EXCLUDEFROMCAPTURE);
            UpdateDpiAndWindowSize();
        }

        private static void UpdateDpiAndWindowSize() {
            uint dpi = 96;
            try { dpi = Win32Ext.GetDpiForWindow(_hwnd); } catch { }
            _dpiScale = dpi > 0 ? dpi / 96f : 1f;
            float sf = _settings != null ? _settings.ScaleFactor : 1.0f;
            int oldW = _winW, oldH = _winH;
            int pad = (int)Math.Ceiling(GlassRenderer.ShadowPadLogical * _dpiScale * Math.Max(1.0f, sf));
            _winW = (int)Math.Ceiling(MaxPillLogicalW * _dpiScale * sf) + pad * 2;
            _winH = (int)Math.Ceiling(MaxPillLogicalH * _dpiScale * sf) + pad * 2;
            if (oldW > 0 && oldH > 0) {
                _winX += (oldW - _winW) / 2;
                _winY += (oldH - _winH) / 2;
            }
            _lastHudKey = "";
            if (_renderer != null && _renderer.Capture.DeskW > 0) _renderer.Resize(_winW, _winH);
            Win32Ext.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, _winX, _winY, _winW, _winH, Win32.SWP_NOACTIVATE);
        }

        private static void RegisterHotkeys() {
            Win32Ext.RegisterHotKey(_hwnd, HotkeySwapSide, 0, 0x77); // F8
            Win32Ext.RegisterHotKey(_hwnd, HotkeyEditMode, 0, 0x78); // F9
            Win32Ext.RegisterHotKey(_hwnd, HotkeyToggleVis, 0, 0x79); // F10
        }

        private static void SetClickThrough(bool enable) {
            long ex = Win32Ext.GetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE).ToInt64();
            if (enable) ex |= Win32.WS_EX_TRANSPARENT;
            else ex &= ~((long)Win32.WS_EX_TRANSPARENT);
            Win32Ext.SetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex));
        }

        private static void SetOverlayVisible(bool show) {
            if (show == _windowShown) return;
            _windowShown = show;
            Win32Ext.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, _winX, _winY, _winW, _winH,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE
                | (show ? Win32.SWP_SHOWWINDOW : Win32.SWP_HIDEWINDOW));
        }

        private static void RunMainLoop() {
            Stopwatch clockSw = Stopwatch.StartNew();
            double lastFrameSec = 0.0;
            double lastDetectSec = -1.0;
            double lastRenderSec = -1.0;
            double lastDiagSec = 0.0;
            int framesInWindow = 0;

            while (_running) {
                Win32.MSG msg;
                while (Win32Ext.PeekMessageW(out msg, IntPtr.Zero, 0, 0, Win32.PM_REMOVE)) {
                    if (msg.message == 0x0012) { _running = false; break; }
                    Win32Ext.TranslateMessage(ref msg);
                    Win32Ext.DispatchMessageW(ref msg);
                }
                if (!_running) break;

                double nowSec = clockSw.Elapsed.TotalSeconds;
                double dt = Math.Max(0.001, Math.Min(0.1, nowSec - lastFrameSec));
                lastFrameSec = nowSec;

                if (_wakeEvent != null && _wakeEvent.WaitOne(0)) {
                    _userHidden = false;
                    _forceShowUntilSec = nowSec + 6.0;
                    if (_tray != null) _tray.ShowStartupTip("灵动岛已在运行中（左键可拖 / 右键设置）");
                }

                if (_settings.UseCustomRegion && _settings.CustomW >= 320 && _settings.CustomH >= 180) {
                    _lastEmu = new EmulatorState {
                        Found = true, Visible = true, Minimized = false, IsForeground = true,
                        X = _settings.CustomX, Y = _settings.CustomY, W = _settings.CustomW, H = _settings.CustomH,
                        Label = "自定义区"
                    };
                } else {
                    _lastEmu = _mumu.Poll();
                }

                bool forceVis = nowSec < _forceShowUntilSec;
                bool shouldShow = !_userHidden;
                if (!forceVis && _lastEmu.Found && (_lastEmu.Minimized || !_lastEmu.Visible)) {
                    shouldShow = false;
                }
                SetOverlayVisible(shouldShow);

                if (shouldShow && _lastEmu.Found && _lastEmu.Visible) {
                    int cx = _lastEmu.X + _lastEmu.W / 2;
                    int cy = _lastEmu.Y + _lastEmu.H / 2;
                    if (_renderer.EnsureMonitorForPoint(_hwnd, _winW, _winH, cx, cy)) {
                        _lastHudKey = "";
                    }
                }

                if (shouldShow && !_dragging) {
                    UpdateDockPosition(_lastEmu);
                }

                if (shouldShow) {
                    double minRenderInterval = _engine.InBattle ? 0.018 : 0.040;
                    if (nowSec - lastRenderSec >= minRenderInterval) {
                        bool deskChanged = _renderer.PollDesktop(0);
                        double detectInterval = _engine.InBattle ? 0.033 : 0.25;
                        if (_lastEmu.Found && _lastEmu.Visible && (nowSec - lastDetectSec >= detectInterval)) {
                            lastDetectSec = nowSec;
                            RunDetectionStep(_lastEmu, nowSec);
                        }
                        IslandVisualModel vm = BuildVisualModel(_lastEmu);
                        bool animActive = _engine.InBattle || Math.Abs(_curPillW - 136f) > 0.5f || _dragging;
                        if (deskChanged || animActive || (nowSec - lastRenderSec >= 0.16)) {
                            RenderIslandFrame(vm, nowSec, Math.Max(0.001, nowSec - lastRenderSec), false);
                            framesInWindow++;
                        }
                        lastRenderSec = nowSec;
                    }
                    Thread.Sleep(_engine.InBattle ? 10 : 20);
                } else {
                    Thread.Sleep(60);
                }

                if (nowSec - lastDiagSec >= 4.0) {
                    int fps = (int)Math.Round(framesInWindow / Math.Max(0.1, nowSec - lastDiagSec));
                    WriteRuntimeDiag(nowSec, fps);
                    framesInWindow = 0;
                    lastDiagSec = nowSec;
                }
            }
        }

        private static void WriteRuntimeDiag(double nowSec, int fps) {
            try {
                string log = string.Format(
                    "time={0:0.0}s fps={1} dpi={2:0.00} desk=({3},{4},{5}x{6}) duplHR=0x{7:X8} acqHR=0x{8:X8} gdiOk={9}\r\n" +
                    "mumuFound={10} mumuVis={11} mumuMin={12} mumuRect=({13},{14},{15}x{16})\r\n" +
                    "winRect=({17},{18},{19}x{20}) shown={21} clickThrough={22} inBattle={23} pill=({24:0}x{25:0}) scale={26:0.00} op={27:0.00}\r\n",
                    nowSec, fps, _dpiScale,
                    _renderer.Capture.DeskX, _renderer.Capture.DeskY, _renderer.Capture.DeskW, _renderer.Capture.DeskH,
                    _renderer.Capture.LastDuplHr, _renderer.Capture.LastAcquireHr, _renderer.Capture.LastGdiOk,
                    _lastEmu.Found, _lastEmu.Visible, _lastEmu.Minimized, _lastEmu.X, _lastEmu.Y, _lastEmu.W, _lastEmu.H,
                    _winX, _winY, _winW, _winH, _windowShown, _clickThrough, _engine.InBattle,
                    _curPillW, _curPillH, _settings.ScaleFactor, _settings.GlassOpacity);
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime.log"), log);
            } catch { }
        }

        private static void UpdateDockPosition(EmulatorState emu) {
            int tx, ty;
            if (_settings.FreePosition) {
                tx = _settings.FreeX;
                ty = _settings.FreeY;
            } else if (emu.Found && emu.Visible) {
                tx = emu.X + (emu.W - _winW) / 2 + _settings.DockOffsetX;
                int padPx = (int)Math.Ceiling(GlassRenderer.ShadowPadLogical * _dpiScale * Math.Max(1.0f, _settings.ScaleFactor));
                int baseY = emu.Y - padPx + (int)(_settings.DockOffsetY * _dpiScale);
                if (emu.Y < 42 && _settings.DockOffsetY <= -20) {
                    baseY = emu.Y + (int)(emu.H * 0.185) - padPx;
                }
                int minY = _renderer.Capture.DeskY - padPx + 2;
                if (baseY < minY) baseY = minY;
                ty = baseY;
            } else {
                tx = _renderer.Capture.DeskX + (_renderer.Capture.DeskW - _winW) / 2;
                ty = _renderer.Capture.DeskY + 12;
            }
            if (Math.Abs(tx - _winX) >= 1 || Math.Abs(ty - _winY) >= 1) {
                _winX = tx; _winY = ty;
                Win32Ext.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, _winX, _winY, _winW, _winH,
                    Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
            }
        }

        private static void RunDetectionStep(EmulatorState emu, double nowSec) {
            int stripH = Math.Max(40, (int)Math.Round(emu.H * 0.20));
            if (!_renderer.ReadDesktopRectBgra(emu.X, emu.Y, emu.W, stripH, ref _topStripBuf)) return;
            _lastTopW = emu.W; _lastTopH = emu.H; _lastStripH = stripH;

            FrameHudObservation hud = _beans.AnalyzeTopStrip(_topStripBuf, emu.W, emu.H, stripH, _engine.Left.MaxSlots, _engine.Right.MaxSlots);
            ClockReading clk = _clock.Read(_topStripBuf, emu.W, emu.H, stripH);

            bool roundReset;
            _engine.Update(hud, clk, nowSec, out roundReset);
            if (roundReset) _sideId.ResetForNewMatch();

            if (_engine.InBattle && !_sideId.ManualOverrideActive) {
                _sideId.ObserveTopStrip(_topStripBuf, emu.W, emu.H, stripH);
                // Sample arena ground ring band during opening seconds (54..60s) or until side is locked
                if (!_sideId.HasNickPatch && (!clk.Valid || clk.Seconds >= 54.0)) {
                    int ay = emu.Y + (int)(emu.H * 0.58);
                    int ah = Math.Max(40, (int)(emu.H * 0.22));
                    if (_renderer.ReadDesktopRectBgra(emu.X, ay, emu.W, ah, ref _arenaBuf)) {
                        _sideId.ObserveArenaGroundRings(_arenaBuf, emu.W, ah);
                        byte[] autoLearned;
                        if (_sideId.TryAutoLearnNickname(_topStripBuf, emu.W, emu.H, stripH, out autoLearned)) {
                            _settings.NickPatch = autoLearned;
                            SettingsStore.Save(_settings);
                        }
                    }
                }
            }
        }

        private static IslandVisualModel BuildVisualModel(EmulatorState emu) {
            IslandVisualModel vm = new IslandVisualModel();
            vm.EditUnlocked = false;
            vm.TotalSeconds = SideCooldownTracker.CooldownDuration;
            vm.TargetSide = _sideId.OpponentSide;

            if (!emu.Found) {
                vm.Mode = IslandMode.Idle;
                vm.StatusHint = "等待 MuMu";
                return vm;
            }
            if (!_engine.InBattle) {
                vm.Mode = IslandMode.Idle;
                vm.StatusHint = _settings.UseCustomRegion ? "待机 · 自定义区" : "待机 · MuMu";
                return vm;
            }

            SideCooldownTracker tr = _sideId.OpponentSide == 0 ? _engine.Left : _engine.Right;
            vm.BeanCount = Math.Max(0, tr.StableCount);
            vm.MaxSlots = tr.MaxSlots;
            vm.BeanColorKind = tr.ColorKind;
            vm.UsingWallClock = _engine.UsingWallClockFallback;

            if (tr.Active) {
                vm.Mode = _engine.IsTimeStopped ? IslandMode.Frozen : IslandMode.Cooldown;
                vm.RemainingSeconds = tr.Remaining;
            } else if (tr.StableCount == 0) {
                // Zero beans: opponent cannot substitute even when 15s cooldown is ready!
                vm.Mode = IslandMode.NoBeans;
                vm.RemainingSeconds = 0.0;
            } else {
                vm.Mode = IslandMode.Ready;
                vm.RemainingSeconds = 0.0;
            }
            return vm;
        }

        private static void RenderIslandFrame(IslandVisualModel vm, double nowSec, double dt, bool vsync) {
            float targetW = 136f, targetH = 34f;
            float accR = 0.45f, accG = 0.65f, accB = 0.95f, accStr = 0.22f;
            float pulse = (float)(0.5 + 0.5 * Math.Sin(nowSec * 3.2));

            if (vm.Mode == IslandMode.Ready) {
                targetW = vm.MaxSlots == 6 ? 196f : 178f;
                targetH = 40f;
                accR = 0.29f; accG = 0.87f; accB = 0.50f; accStr = 0.42f;
            } else if (vm.Mode == IslandMode.NoBeans) {
                targetW = vm.MaxSlots == 6 ? 214f : 196f;
                targetH = 40f;
                accR = 0.55f; accG = 0.62f; accB = 0.74f; accStr = 0.24f;
            } else if (vm.Mode == IslandMode.Cooldown) {
                targetW = vm.MaxSlots == 6 ? 228f : 210f;
                targetH = 48f;
                if (vm.RemainingSeconds <= 3.0) {
                    pulse = (float)(0.5 + 0.5 * Math.Sin(nowSec * 12.0));
                    accR = 1.0f; accG = 0.32f; accB = 0.34f; accStr = 0.95f;
                } else {
                    accR = 1.0f; accG = 0.78f; accB = 0.28f; accStr = 0.52f;
                }
            } else if (vm.Mode == IslandMode.Frozen) {
                targetW = vm.MaxSlots == 6 ? 234f : 216f;
                targetH = 48f;
                accR = 0.36f; accG = 0.78f; accB = 1.0f; accStr = 0.75f;
            }
            float sf = _settings.ScaleFactor;
            float k = 1f - (float)Math.Exp(-dt * 14.0);
            _curPillW += (targetW - _curPillW) * k;
            _curPillH += (targetH - _curPillH) * k;
            if (Math.Abs(targetW - _curPillW) < 0.2f) _curPillW = targetW;
            if (Math.Abs(targetH - _curPillH) < 0.2f) _curPillH = targetH;

            float effDpi = _dpiScale * sf;
            int hudPxW = (int)Math.Ceiling(targetW * effDpi);
            int hudPxH = (int)Math.Ceiling(targetH * effDpi);
            int remTenths = (int)Math.Round(vm.RemainingSeconds * 10.0);
            int pulseBucket = (int)(pulse * 6f);
            int scaleBucket = (int)Math.Round(sf * 100f);
            string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}",
                (int)vm.Mode, remTenths, vm.TargetSide, vm.BeanCount, vm.MaxSlots,
                vm.BeanColorKind, vm.UsingWallClock ? 1 : 0, scaleBucket, vm.StatusHint, pulseBucket);
            if (key != _lastHudKey) {
                _lastHudKey = key;
                Bitmap bmp = _painter.Paint(hudPxW, hudPxH, effDpi, vm, pulse);
                _renderer.UploadHudBitmap(bmp);
            }

            _lastVm = vm;
            _lastRenderNowSec = nowSec;
            // Option 1 transparency: glass fades by GlassOpacity while foreground HUD stays crisp (0.94..1.00)
            float hudOp = Math.Max(0.92f, Math.Min(1.0f, 0.88f + 0.12f * _settings.GlassOpacity));
            IslandRenderState irs = new IslandRenderState {
                PillW = _curPillW, PillH = _curPillH,
                ScaleFactor = sf, GlassOpacity = _settings.GlassOpacity,
                AccentR = accR, AccentG = accG, AccentB = accB,
                AccentStrength = accStr, AccentPulse = pulse, HudOpacity = hudOp
            };
            _renderer.Render(_winX, _winY, _dpiScale, _style, irs, vsync);
        }

        private static void RunSnapshotDemo(string outPath, string bgPath, string demoMode) {
            if (!string.IsNullOrEmpty(bgPath) && File.Exists(bgPath)) _renderer.LoadBackdropImage(bgPath);
            _winX = _renderer.Capture.DeskX + (_renderer.Capture.DeskW - _winW) / 2;
            _winY = _renderer.Capture.DeskY + 6;
            IslandVisualModel vm = new IslandVisualModel {
                Mode = IslandMode.Cooldown, RemainingSeconds = 11.4, TotalSeconds = 15.0,
                TargetSide = 0, BeanCount = 3, MaxSlots = 4, BeanColorKind = 0
            };
            if (demoMode == "ready6") {
                vm.Mode = IslandMode.Ready; vm.BeanCount = 6; vm.MaxSlots = 6; vm.BeanColorKind = 2;
            } else if (demoMode == "urgent") {
                vm.Mode = IslandMode.Cooldown; vm.RemainingSeconds = 2.4; vm.BeanCount = 3; vm.MaxSlots = 4; vm.BeanColorKind = 3;
            } else if (demoMode == "frozen") {
                vm.Mode = IslandMode.Frozen; vm.RemainingSeconds = 8.7; vm.BeanCount = 2; vm.MaxSlots = 4; vm.BeanColorKind = 0;
            } else if (demoMode == "nobeans") {
                vm.Mode = IslandMode.NoBeans; vm.BeanCount = 0; vm.MaxSlots = 4; vm.BeanColorKind = 0;
            } else if (demoMode == "idle") {
                vm.Mode = IslandMode.Idle; vm.StatusHint = "待机 · MuMu";
            }
            _curPillW = 210f; _curPillH = 48f;
            for (int i = 0; i < 4; i++) RenderIslandFrame(vm, 0.5, 0.5, false);
            _renderer.SaveCompositePreview(outPath, _winX, _winY);
        }

        private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam) {
            switch (msg) {
                case Win32.WM_HOTKEY: {
                    int id = wParam.ToInt32();
                    if (id == HotkeySwapSide) {
                        byte[] learned;
                        _sideId.ToggleManual(_topStripBuf, _lastTopW, _lastTopH, _lastStripH, out learned);
                        if (learned != null) { _settings.NickPatch = learned; SettingsStore.Save(_settings); }
                    } else if (id == HotkeyEditMode) {
                        _clickThrough = !_clickThrough;
                        _settings.ClickThrough = _clickThrough;
                        SetClickThrough(_clickThrough);
                        SettingsStore.Save(_settings);
                    } else if (id == HotkeyToggleVis) {
                        _userHidden = !_userHidden;
                    }
                    return IntPtr.Zero;
                }
                case Win32.WM_NCHITTEST: {
                    if (_clickThrough) return (IntPtr)Win32.HTTRANSPARENT;
                    int sx = (short)(lParam.ToInt64() & 0xFFFF);
                    int sy = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
                    float lx = sx - (_winX + _winW * 0.5f);
                    float ly = sy - (_winY + _winH * 0.5f);
                    float eff = _dpiScale * _settings.ScaleFactor;
                    float hw = _curPillW * eff * 0.5f + 4f;
                    float hh = _curPillH * eff * 0.5f + 4f;
                    return (Math.Abs(lx) <= hw && Math.Abs(ly) <= hh) ? (IntPtr)Win32.HTCLIENT : (IntPtr)Win32.HTTRANSPARENT;
                }
                case Win32.WM_SETCURSOR:
                    Win32Ext.SetCursor(Win32Ext.LoadCursorW(IntPtr.Zero, (IntPtr)(_dragging ? Win32.IDC_SIZEALL : Win32.IDC_ARROW)));
                    return (IntPtr)1;
                case Win32.WM_LBUTTONDOWN:
                    if (!_clickThrough) {
                        _dragging = true;
                        Win32Ext.GetCursorPos(out _dragStartCursor);
                        _dragStartWinX = _winX; _dragStartWinY = _winY;
                        Win32Ext.SetCapture(hwnd);
                    }
                    return IntPtr.Zero;
                case Win32.WM_MOUSEMOVE:
                    if (_dragging) {
                        Win32.POINT cur; Win32Ext.GetCursorPos(out cur);
                        _winX = _dragStartWinX + (cur.X - _dragStartCursor.X);
                        _winY = _dragStartWinY + (cur.Y - _dragStartCursor.Y);
                        Win32Ext.SetWindowPos(hwnd, Win32.HWND_TOPMOST, _winX, _winY, _winW, _winH, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
                        _renderer.PollDesktop(0);
                        RenderIslandFrame(_lastVm, _lastRenderNowSec, 0.016, false);
                    }
                    return IntPtr.Zero;
                case Win32.WM_LBUTTONUP:
                    if (_dragging) {
                        _dragging = false;
                        Win32Ext.ReleaseCapture();
                        if (_lastEmu.Found && _lastEmu.Visible && !_settings.FreePosition) {
                            int padPx = (int)Math.Ceiling(GlassRenderer.ShadowPadLogical * _dpiScale * Math.Max(1.0f, _settings.ScaleFactor));
                            _settings.DockOffsetX = _winX - (_lastEmu.X + (_lastEmu.W - _winW) / 2);
                            _settings.DockOffsetY = (int)Math.Round((_winY - (_lastEmu.Y - padPx)) / _dpiScale);
                        } else {
                            _settings.FreeX = _winX; _settings.FreeY = _winY;
                        }
                        SettingsStore.Save(_settings);
                    }
                    return IntPtr.Zero;
                case Win32.WM_MOUSEWHEEL: {
                    if (!_clickThrough) {
                        int delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
                        float step = delta > 0 ? 1f : -1f;
                        bool ctrl = (Win32Ext.GetKeyState(Win32.VK_CONTROL) & 0x8000) != 0;
                        if (ctrl) {
                            _settings.ScaleFactor = Math.Max(0.70f, Math.Min(1.60f, _settings.ScaleFactor + step * 0.05f));
                            UpdateDpiAndWindowSize();
                        } else {
                            _settings.GlassOpacity = Math.Max(0.25f, Math.Min(1.00f, _settings.GlassOpacity + step * 0.06f));
                        }
                        SettingsStore.Save(_settings);
                    }
                    return IntPtr.Zero;
                }
                case Win32.WM_RBUTTONUP:
                    if (!_clickThrough) ShowContextMenu();
                    return IntPtr.Zero;
                case Win32.WM_DPICHANGED:
                    UpdateDpiAndWindowSize();
                    return IntPtr.Zero;
                case Win32.WM_DESTROY:
                    _running = false; Win32Ext.PostQuitMessage(0);
                    return IntPtr.Zero;
            }
            return Win32Ext.DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        private static void ShowContextMenu() {
            IntPtr menu = Win32Ext.CreatePopupMenu();
            string hdr = string.Format("大小 {0:0}% | 底板透明 {1:0}% | 昵称:{2}",
                _settings.ScaleFactor * 100f, _settings.GlassOpacity * 100f, _sideId.HasNickPatch ? "已记住" : "自动学习中");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | Win32.MF_GRAYED, (UIntPtr)99, hdr);
            Win32Ext.AppendMenuW(menu, Win32.MF_SEPARATOR, UIntPtr.Zero, null);

            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (Math.Abs(_settings.ScaleFactor - 0.80f) < 0.04f ? Win32.MF_CHECKED : 0), (UIntPtr)30, "大小：紧凑 (80%)");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (Math.Abs(_settings.ScaleFactor - 1.00f) < 0.04f ? Win32.MF_CHECKED : 0), (UIntPtr)31, "大小：标准 (100%)");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (Math.Abs(_settings.ScaleFactor - 1.20f) < 0.04f ? Win32.MF_CHECKED : 0), (UIntPtr)32, "大小：偏大 (120%)");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (Math.Abs(_settings.ScaleFactor - 1.40f) < 0.04f ? Win32.MF_CHECKED : 0), (UIntPtr)33, "大小：大号 (140%)  [Ctrl+滚轮微调]");
            Win32Ext.AppendMenuW(menu, Win32.MF_SEPARATOR, UIntPtr.Zero, null);

            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (Math.Abs(_settings.GlassOpacity - 0.35f) < 0.06f ? Win32.MF_CHECKED : 0), (UIntPtr)40, "底板透明度：超透 (35%，字保清晰)");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (Math.Abs(_settings.GlassOpacity - 0.55f) < 0.06f ? Win32.MF_CHECKED : 0), (UIntPtr)41, "底板透明度：轻透 (55%，字保清晰)");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (Math.Abs(_settings.GlassOpacity - 0.85f) < 0.06f ? Win32.MF_CHECKED : 0), (UIntPtr)42, "底板透明度：适中 (85%，字保清晰)");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (Math.Abs(_settings.GlassOpacity - 1.00f) < 0.05f ? Win32.MF_CHECKED : 0), (UIntPtr)43, "底板透明度：扎实 (100%)  [滚轮微调]");
            Win32Ext.AppendMenuW(menu, Win32.MF_SEPARATOR, UIntPtr.Zero, null);

            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (_settings.PresetId == 1 ? Win32.MF_CHECKED : 0), (UIntPtr)1, "玻璃材质：水滴灵动 (Liquid Drop)");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (_settings.PresetId == 2 ? Win32.MF_CHECKED : 0), (UIntPtr)2, "玻璃材质：深邃磨砂 (Deep Frost)");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (_settings.PresetId == 3 ? Win32.MF_CHECKED : 0), (UIntPtr)3, "玻璃材质：光学晶透 (Crystal Lens)");
            Win32Ext.AppendMenuW(menu, Win32.MF_SEPARATOR, UIntPtr.Zero, null);

            Win32Ext.AppendMenuW(menu, Win32.MF_STRING, (UIntPtr)10, "切换对手侧 1P/2P 并记住我方昵称 (F8)");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING, (UIntPtr)14, "清除已记住昵称（换号/重学）");
            Win32Ext.AppendMenuW(menu, Win32.MF_SEPARATOR, UIntPtr.Zero, null);
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (_settings.UseCustomRegion ? Win32.MF_CHECKED : 0), (UIntPtr)15, "框选游戏画面（适配其他模拟器/黑边/副屏）");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (!_settings.UseCustomRegion ? Win32.MF_CHECKED : 0), (UIntPtr)16, "自动识别 MuMu 窗口");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (!_settings.FreePosition ? Win32.MF_CHECKED : 0), (UIntPtr)11, "吸附游戏顶部自动跟随");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING, (UIntPtr)12, "重置默认位置与大小");
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING | (_clickThrough ? Win32.MF_CHECKED : 0), (UIntPtr)13, "锁定鼠标穿透防误触 (按 F9 解除)");
            Win32Ext.AppendMenuW(menu, Win32.MF_SEPARATOR, UIntPtr.Zero, null);
            Win32Ext.AppendMenuW(menu, Win32.MF_STRING, (UIntPtr)20, "退出计时器");

            Win32.POINT pt; Win32Ext.GetCursorPos(out pt);
            Win32Ext.SetForegroundWindow(_hwnd);
            int cmd = Win32Ext.TrackPopupMenu(menu, Win32.TPM_RIGHTBUTTON | Win32.TPM_RETURNCMD, pt.X, pt.Y, 0, _hwnd, IntPtr.Zero);
            Win32Ext.DestroyMenu(menu);

            if (cmd >= 1 && cmd <= 3) { _settings.PresetId = cmd; _style = GlassStyle.Preset(cmd); SettingsStore.Save(_settings); }
            else if (cmd == 30) { _settings.ScaleFactor = 0.80f; UpdateDpiAndWindowSize(); SettingsStore.Save(_settings); }
            else if (cmd == 31) { _settings.ScaleFactor = 1.00f; UpdateDpiAndWindowSize(); SettingsStore.Save(_settings); }
            else if (cmd == 32) { _settings.ScaleFactor = 1.20f; UpdateDpiAndWindowSize(); SettingsStore.Save(_settings); }
            else if (cmd == 33) { _settings.ScaleFactor = 1.40f; UpdateDpiAndWindowSize(); SettingsStore.Save(_settings); }
            else if (cmd == 40) { _settings.GlassOpacity = 0.35f; SettingsStore.Save(_settings); }
            else if (cmd == 41) { _settings.GlassOpacity = 0.55f; SettingsStore.Save(_settings); }
            else if (cmd == 42) { _settings.GlassOpacity = 0.85f; SettingsStore.Save(_settings); }
            else if (cmd == 43) { _settings.GlassOpacity = 1.00f; SettingsStore.Save(_settings); }
            else if (cmd == 10) {
                byte[] learned; _sideId.ToggleManual(_topStripBuf, _lastTopW, _lastTopH, _lastStripH, out learned);
                if (learned != null) { _settings.NickPatch = learned; SettingsStore.Save(_settings); }
            } else if (cmd == 14) {
                _sideId.ClearNickPatch(); _settings.NickPatch = null; SettingsStore.Save(_settings);
            } else if (cmd == 15) {
                RunRegionSelection();
            } else if (cmd == 16) {
                _settings.UseCustomRegion = false; SettingsStore.Save(_settings); _engine.ResetAll();
            } else if (cmd == 11) { _settings.FreePosition = !_settings.FreePosition; SettingsStore.Save(_settings); }
            else if (cmd == 12) {
                _settings.FreePosition = false; _settings.DockOffsetX = 0; _settings.DockOffsetY = 8;
                _settings.ScaleFactor = 1.00f; _settings.GlassOpacity = 0.85f;
                UpdateDpiAndWindowSize(); SettingsStore.Save(_settings);
            } else if (cmd == 13) {
                _clickThrough = !_clickThrough; _settings.ClickThrough = _clickThrough;
                SetClickThrough(_clickThrough); SettingsStore.Save(_settings);
            } else if (cmd == 20) { _running = false; Win32Ext.PostQuitMessage(0); }
        }

        private static void RunRegionSelection() {
            SetOverlayVisible(false);
            try {
                using (RegionSelectOverlay ov = new RegionSelectOverlay()) {
                    ov.ShowDialog();
                    if (ov.Confirmed) {
                        Rectangle r = ov.SelectedScreenRect;
                        _settings.UseCustomRegion = true;
                        _settings.CustomX = r.X;
                        _settings.CustomY = r.Y;
                        _settings.CustomW = r.Width;
                        _settings.CustomH = r.Height;
                        SettingsStore.Save(_settings);
                        _engine.ResetAll();
                        _sideId.ResetForNewMatch();
                        _renderer.EnsureMonitorForPoint(_hwnd, _winW, _winH, r.X + r.Width / 2, r.Y + r.Height / 2);
                        _lastHudKey = "";
                        if (_tray != null) _tray.ShowStartupTip("已锁定自定义游戏画面区域 (" + r.Width + "x" + r.Height + ")");
                    }
                }
            } finally {
                _forceShowUntilSec = _lastRenderNowSec + 5.0;
                SetOverlayVisible(!_userHidden);
            }
        }
    }
}
