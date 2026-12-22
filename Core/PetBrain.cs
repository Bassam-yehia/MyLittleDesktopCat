using System;
using System.Collections.Generic;
using System.Windows;
using MyLittleDesktopCat.Models;

namespace MyLittleDesktopCat.Core
{
    public sealed class WorldSnapshot
    {
        public Rect ActiveWorkArea { get; set; }
        public Rect CombinedWorkArea { get; set; }
        public IReadOnlyList<Rect> AllWorkAreas { get; set; } = Array.Empty<Rect>();
        public IReadOnlyList<Rect> WindowLedges { get; set; } = Array.Empty<Rect>();
        public IReadOnlyList<DesktopIconInfo> VisibleDesktopIcons { get; set; } = Array.Empty<DesktopIconInfo>();
        public Point CursorPosition { get; set; }
        public double CursorSpeed { get; set; }
        public double UserIdleSeconds { get; set; }
        public double CatSize { get; set; }
        public double DpiScale { get; set; } = 1.0;
    }

    public enum TickRateMode
    {
        Active60Fps,
        Calm12Fps,
        Sleep4Fps
    }

    public sealed class PetBrain
    {
        private readonly Random _rng = new();
        private readonly SpriteAnimator _animator;

        public PetState State { get; private set; } = PetState.IdleSit;
        public PetNeeds Needs { get; } = new();

        // Always in native Windows physical virtual-screen pixels!
        public double X { get; set; }
        public double Y { get; set; }
        public double Vx { get; private set; }
        public double Vy { get; private set; }
        public bool FacingRight { get; private set; } = true;
        public bool IsPaused { get; set; }

        private double _stateTimer;
        private double _stateDuration;
        private double _microBehaviorTimer;
        private double _targetX;
        private bool _hasTarget;
        private double _paceFactor = 1.0;
        private double _stridePhase;
        private bool _stoppingToSit;
        private bool _wasUserIdleNapping;
        private bool _pendingWakeStretch;
        private double _wakeDelayTimer;
        private double _cursorChaseCooldown;
        private double _iconPlayCooldown;
        private double _startleCooldown;
        private double _pawPlayRemaining;

        // Parachute descent state
        private bool _droppedFromPickup;
        private double _dropStartY;
        private double _parachutePhase;

        // Desktop folder & icon interaction state
        private DesktopIconInfo? _targetIcon;
        private bool _pendingIconJump;
        private bool _pendingAutoJump;
        private double _pendingJumpVx;
        private double _pendingJumpVy;
        private bool _pendingSleepAfterYawn;

        private const double BaseGravity = 1120.0;
        // Stride-locked speeds measured in sprite pixels (auto-scaled by CatSize / 48.0).
        private const double WalkStrideSpritePx = 22.0;
        private const double RunStrideSpritePx = 42.0;
        private const double BaseWalkSpriteSpeed = 29.0;
        private const double BaseRunSpriteSpeed = 84.0;
        private const double ParachuteTerminalVy = 78.0;
        private const double ParachuteSwayAmp = 38.0;

        public PetBrain(SpriteAnimator animator, CatSettings settings)
        {
            _animator = animator;
            Needs.Energy = settings.SavedEnergy;
            Needs.Affection = settings.SavedAffection;
            Needs.Clamp();
            EnterState(PetState.IdleSit, 2.6);
        }

        public static double FootOffset(double catSize) => Math.Round(catSize * (3.0 / 48.0));

        public TickRateMode RecommendedTickRate
        {
            get
            {
                if (IsPaused || State == PetState.Sleeping) return TickRateMode.Sleep4Fps;
                if (State is PetState.Walk or PetState.Run or PetState.Jump or PetState.Falling
                    or PetState.ChaseCursor or PetState.InvestigateIcon or PetState.PickedUp
                    or PetState.ParachuteOpen or PetState.ParachuteGlide or PetState.ParachuteLand
                    or PetState.StartleHop or PetState.ChaseButterfly or PetState.RollBelly
                    or PetState.IconPlay or PetState.PounceCrouch or PetState.EatTreat
                    || Math.Abs(Vx) > 1.0)
                {
                    return TickRateMode.Active60Fps;
                }
                return TickRateMode.Calm12Fps;
            }
        }

        public string GetFriendlyStatus() => State switch
        {
            PetState.IdleSit => "Relaxing",
            PetState.Walk => "Exploring",
            PetState.Run => "Zoomies!",
            PetState.Jump => "Hopping",
            PetState.Land => "Soft landing",
            PetState.Falling => "Wheee!",
            PetState.ParachuteOpen => "Popping parachute!",
            PetState.ParachuteGlide => "Gliding gently down",
            PetState.ParachuteLand => "Safe touchdown!",
            PetState.Stretch => "Big stretch",
            PetState.Yawn => "Big sleepy yawn",
            PetState.SleepCurl => "Curling up...",
            PetState.Sleeping => "Sleeping (Zzz)",
            PetState.WakeStretch => "Waking up!",
            PetState.LoafSit => "Cozy cat loaf",
            PetState.PawPlay => "Batting yarn ball",
            PetState.ChaseButterfly => "Chasing a butterfly!",
            PetState.PounceCrouch => "Wiggling to pounce!",
            PetState.IconPlay => _targetIcon?.IsFolder == true ? "Playing with a folder" : "Poking a desktop icon",
            PetState.PeekHide => "Peeking playfully",
            PetState.RollBelly => "Happy belly roll!",
            PetState.EatTreat => "Munching fish treat",
            PetState.StartleHop => "Whoa! Startled!",
            PetState.PickedUp => "Being held!",
            PetState.Petted => "Purring happily",
            PetState.InvestigateIcon => _targetIcon?.IsFolder == true ? "Heading to a folder" : "Checking out an icon",
            PetState.ChaseCursor => "Chasing your mouse!",
            _ => "Happy"
        };

        public void TriggerSystemSleep()
        {
            _pendingWakeStretch = false;
            _pendingSleepAfterYawn = false;
            _pendingAutoJump = false;
            _stoppingToSit = false;
            _droppedFromPickup = false;
            Vx = 0; Vy = 0; _hasTarget = false;
            State = PetState.Sleeping;
            _stateTimer = 0;
            _stateDuration = 99999;
            _animator.Play("sleep_loop");
        }

        public void TriggerSystemWake()
        {
            _pendingWakeStretch = true;
            _wakeDelayTimer = 1.25;
            Needs.Energy = Math.Max(Needs.Energy, 0.88);
            Needs.Playfulness = Math.Max(Needs.Playfulness, 0.72);
        }

        public void PutToSleepManually()
        {
            if (State is PetState.Sleeping or PetState.SleepCurl) return;
            _wasUserIdleNapping = false;
            _pendingSleepAfterYawn = true;
            EnterState(PetState.Yawn, 1.15);
        }

        public void WakeUpManually()
        {
            _pendingWakeStretch = false;
            _pendingSleepAfterYawn = false;
            _wasUserIdleNapping = false;
            Needs.Energy = Math.Max(Needs.Energy, 0.75);
            EnterState(PetState.WakeStretch, 1.8);
        }

        public void TriggerPetted()
        {
            if (State == PetState.PickedUp) return;
            if (State is PetState.Sleeping or PetState.SleepCurl) { WakeUpManually(); return; }
            Needs.Affection = Math.Min(1.0, Needs.Affection + 0.14);
            Needs.Playfulness = Math.Min(1.0, Needs.Playfulness + 0.06);

            if (Needs.Affection > 0.72 && _rng.NextDouble() < 0.42)
                EnterState(PetState.RollBelly, 3.0);
            else
                EnterState(PetState.Petted, 2.2);
        }

        public void TriggerPlayfulTreat() => TriggerFeedTreat();

        public void TriggerFeedTreat()
        {
            _pendingWakeStretch = false;
            _pendingSleepAfterYawn = false;
            _wasUserIdleNapping = false;
            Needs.Energy = Math.Min(1.0, Needs.Energy + 0.20);
            Needs.Affection = Math.Min(1.0, Needs.Affection + 0.18);
            Needs.Playfulness = Math.Min(1.0, Needs.Playfulness + 0.22);
            EnterState(PetState.EatTreat, 3.2);
        }

        public void TriggerParachuteDrop(double x, double topY)
        {
            _pendingWakeStretch = false;
            _pendingSleepAfterYawn = false;
            _pendingAutoJump = false;
            _stoppingToSit = false;
            _wasUserIdleNapping = false;
            _hasTarget = false;
            _targetIcon = null;
            _pendingIconJump = false;
            X = x;
            Y = topY;
            Vx = 0;
            Vy = 40;
            _droppedFromPickup = true;
            _dropStartY = topY;
            _parachutePhase = 0;
            EnterState(PetState.ParachuteOpen, 0.36);
        }

        public bool TriggerPlayWithIcon(WorldSnapshot world)
        {
            _pendingWakeStretch = false;
            _pendingSleepAfterYawn = false;
            _wasUserIdleNapping = false;
            _iconPlayCooldown = 0;

            if (TryPickReachableIcon(world, Math.Max(0.75, world.DpiScale), preferFolders: true, out DesktopIconInfo icon))
            {
                _targetIcon = icon;
                _targetX = icon.Center.X;
                _hasTarget = true;
                FacingRight = _targetX >= X;
                EnterState(PetState.InvestigateIcon, 12.0);
                return true;
            }

            // If all desktop icons are covered by open windows, play with yarn ball instead!
            _pawPlayRemaining = 2.8;
            EnterState(PetState.PawPlay, _pawPlayRemaining);
            return false;
        }

        public void TriggerStartle(bool awayFromRight, double dpi)
        {
            if (_startleCooldown > 0 || State is PetState.PickedUp or PetState.ParachuteOpen or PetState.ParachuteGlide)
                return;

            _startleCooldown = 20.0;
            _pendingSleepAfterYawn = false;
            _pendingAutoJump = false;
            _stoppingToSit = false;
            _wasUserIdleNapping = false;
            _hasTarget = false;
            FacingRight = !awayFromRight;
            Vx = (awayFromRight ? -1.0 : 1.0) * 65.0 * dpi;
            Vy = -195.0 * dpi;
            EnterState(PetState.StartleHop, 0.55);
        }

        public void CallToPosition(double targetX, double targetY)
        {
            _pendingWakeStretch = false;
            _pendingSleepAfterYawn = false;
            _pendingAutoJump = false;
            _stoppingToSit = false;
            _wasUserIdleNapping = false;
            X = targetX;
            Y = targetY;
            Vx = 0;
            Vy = -80;
            _droppedFromPickup = true;
            _dropStartY = targetY;
            EnterState(PetState.Falling, 10.0);
        }

        public void BeginPickUp()
        {
            _pendingWakeStretch = false;
            _pendingSleepAfterYawn = false;
            _pendingAutoJump = false;
            _stoppingToSit = false;
            _wasUserIdleNapping = false;
            _hasTarget = false;
            _targetIcon = null;
            _pendingIconJump = false;
            _droppedFromPickup = false;
            Vx = 0;
            Vy = 0;
            EnterState(PetState.PickedUp, 9999);
        }

        public void EndPickUp(double throwVx)
        {
            Vx = Math.Clamp(throwVx, -340.0, 340.0);
            Vy = 0;
            _droppedFromPickup = true;
            _dropStartY = Y;
            if (Math.Abs(Vx) > 20) FacingRight = Vx >= 0;
            EnterState(PetState.Falling, 10.0);
        }

        public void Update(double dt, WorldSnapshot world, CatSettings settings)
        {
            if (IsPaused) return;
            dt = Math.Clamp(dt, 0.005, 0.12);
            double dpi = Math.Max(0.75, world.DpiScale);

            if (_pendingWakeStretch)
            {
                _wakeDelayTimer -= dt;
                if (_wakeDelayTimer <= 0)
                {
                    _pendingWakeStretch = false;
                    EnterState(PetState.WakeStretch, 1.8);
                }
            }

            _cursorChaseCooldown = Math.Max(0, _cursorChaseCooldown - dt);
            _iconPlayCooldown = Math.Max(0, _iconPlayCooldown - dt);
            _startleCooldown = Math.Max(0, _startleCooldown - dt);
            _stateTimer += dt;

            UpdateNeeds(dt, settings);

            double spriteScale = Math.Max(1.0, world.CatSize / 48.0);
            PetState stateBefore = State;
            bool isLocomotion = stateBefore is PetState.Walk or PetState.InvestigateIcon
                or PetState.Run or PetState.ChaseCursor;

            if (!isLocomotion)
                _animator.Update(dt);

            if (State == PetState.PickedUp) return;

            double prevX = X;

            double floorY = FindSupportingSurfaceY(world, settings.SitOnWindows, settings.InteractWithDesktopIcons,
                out bool onWindowLedge, out bool onIconPerch);

            // Smooth surface transitions when walking off ledges, folders, or between monitors of different heights
            if (State is not (PetState.Falling or PetState.Jump or PetState.ParachuteOpen
                or PetState.ParachuteGlide or PetState.StartleHop))
            {
                if (Y < floorY - 8.0)
                {
                    double dropDist = floorY - Y;
                    if (settings.ParachuteOnDrop && dropDist > 135.0 * dpi && _rng.NextDouble() < 0.55)
                        _droppedFromPickup = true;
                    _dropStartY = Y;
                    Vy = 0;
                    EnterState(PetState.Falling, 10.0);
                }
                else if (Y > floorY + 18.0)
                {
                    double rise = Math.Min(420.0, Y - floorY + 28.0);
                    double g = BaseGravity * dpi;
                    Vy = -Math.Clamp(Math.Sqrt(2.0 * g * rise), 240.0 * dpi, 620.0 * dpi);
                    Vx = (FacingRight ? 1.0 : -1.0) * Math.Max(Math.Abs(Vx), 95.0 * dpi);
                    EnterState(PetState.Jump, 2.5);
                }
            }

            switch (State)
            {
                case PetState.Falling: UpdateFalling(dt, world, settings, dpi); break;
                case PetState.ParachuteOpen: UpdateParachuteOpen(dt, world, settings, dpi); break;
                case PetState.ParachuteGlide: UpdateParachuteGlide(dt, world, settings, dpi); break;
                case PetState.ParachuteLand:
                    SmoothBrake(dt);
                    Y = ExpLerp(Y, floorY, 18.0, dt);
                    if (_animator.IsFinished || _stateTimer >= 0.44) EnterState(PetState.IdleSit, NextRange(2.0, 3.8));
                    break;
                case PetState.Jump: UpdateJump(dt, world, settings, dpi); break;
                case PetState.StartleHop: UpdateStartleHop(dt, world, settings, dpi); break;
                case PetState.Land:
                    SmoothBrake(dt);
                    Y = ExpLerp(Y, floorY, 18.0, dt);
                    if (_animator.IsFinished || _stateTimer >= 0.42) EnterState(PetState.IdleSit, NextRange(1.8, 3.6));
                    break;
                case PetState.IdleSit: UpdateIdle(dt, world, settings, floorY, onWindowLedge || onIconPerch, dpi); break;
                case PetState.Walk:
                case PetState.Run: UpdateLocomotion(dt, world, settings, floorY, onWindowLedge, onIconPerch, dpi, spriteScale); break;
                case PetState.ChaseCursor: UpdateChaseCursor(dt, world, settings, floorY, dpi, spriteScale); break;
                case PetState.InvestigateIcon: UpdateInvestigateIcon(dt, world, settings, floorY, dpi, spriteScale); break;
                case PetState.PounceCrouch: UpdatePounceCrouch(dt, world, settings, floorY, dpi); break;
                case PetState.IconPlay:
                case PetState.PeekHide:
                case PetState.ChaseButterfly:
                case PetState.RollBelly:
                case PetState.EatTreat:
                case PetState.LoafSit:
                    SmoothBrake(dt);
                    Y = ExpLerp(Y, floorY, 16.0, dt);
                    if (_stateTimer >= _stateDuration)
                        EnterState(PetState.IdleSit, NextRange(2.0, 4.5));
                    break;
                case PetState.PawPlay:
                    SmoothBrake(dt);
                    Y = ExpLerp(Y, floorY, 16.0, dt);
                    _pawPlayRemaining -= dt;
                    if (_pawPlayRemaining <= 0) EnterState(PetState.IdleSit, NextRange(2.0, 4.5));
                    break;
                case PetState.Stretch:
                    SmoothBrake(dt);
                    Y = ExpLerp(Y, floorY, 16.0, dt);
                    if (_animator.IsFinished || _stateTimer >= _stateDuration) EnterState(PetState.IdleSit, NextRange(2.2, 4.8));
                    break;
                case PetState.Yawn:
                    SmoothBrake(dt);
                    Y = ExpLerp(Y, floorY, 16.0, dt);
                    if (_animator.IsFinished || _stateTimer >= _stateDuration)
                    {
                        if (_pendingSleepAfterYawn)
                        {
                            _pendingSleepAfterYawn = false;
                            EnterState(PetState.SleepCurl, 0.9);
                        }
                        else
                        {
                            EnterState(PetState.IdleSit, NextRange(2.0, 4.0));
                        }
                    }
                    break;
                case PetState.SleepCurl:
                    SmoothBrake(dt);
                    Y = ExpLerp(Y, floorY, 16.0, dt);
                    if (_animator.IsFinished || _stateTimer >= 0.95) EnterState(PetState.Sleeping, NextRange(24.0, 56.0));
                    break;
                case PetState.Sleeping:
                    SmoothBrake(dt);
                    Y = ExpLerp(Y, floorY, 16.0, dt);
                    UpdateSleeping(world);
                    break;
                case PetState.WakeStretch:
                    SmoothBrake(dt);
                    Y = ExpLerp(Y, floorY, 16.0, dt);
                    if (_animator.IsFinished || _stateTimer >= 1.9) EnterState(PetState.IdleSit, NextRange(2.0, 4.0));
                    break;
                case PetState.Petted:
                    SmoothBrake(dt);
                    Y = ExpLerp(Y, floorY, 16.0, dt);
                    if (_stateTimer >= _stateDuration) EnterState(PetState.IdleSit, NextRange(2.5, 5.0));
                    break;
            }

            ClampToMonitors(world, settings.AllowMultiMonitor);

            // Distance-driven stride locking eliminates foot-skating / moonwalking completely.
            if (isLocomotion)
            {
                if (State is PetState.Walk or PetState.InvestigateIcon)
                {
                    double movedX = Math.Abs(X - prevX);
                    double stridePx = WalkStrideSpritePx * spriteScale;
                    double cycles = movedX / Math.Max(1.0, stridePx);
                    _stridePhase = (_stridePhase + cycles) % 1.0;
                    double clipDur = _animator.CurrentClipFrameCount / Math.Max(0.5, _animator.CurrentClipFps);
                    _animator.Update(cycles * clipDur);
                }
                else if (State is PetState.Run or PetState.ChaseCursor)
                {
                    double movedX = Math.Abs(X - prevX);
                    double stridePx = RunStrideSpritePx * spriteScale;
                    double cycles = movedX / Math.Max(1.0, stridePx);
                    _stridePhase = (_stridePhase + cycles) % 1.0;
                    double clipDur = _animator.CurrentClipFrameCount / Math.Max(0.5, _animator.CurrentClipFps);
                    _animator.Update(Math.Max(cycles * clipDur, dt * 0.25));
                }
                else
                {
                    _animator.Update(dt);
                }
            }
        }

        private void SmoothBrake(double dt)
        {
            if (Math.Abs(Vx) > 2.0)
            {
                Vx = ExpLerp(Vx, 0.0, 15.0, dt);
                X += Vx * dt;
            }
            else
            {
                Vx = 0.0;
            }
        }

        private void UpdateNeeds(double dt, CatSettings settings)
        {
            double act = 0.6 + settings.ActivityLevel * 0.8;
            switch (State)
            {
                case PetState.Sleeping:
                case PetState.LoafSit:
                    Needs.Energy += dt * (State == PetState.Sleeping ? 0.025 : 0.008);
                    Needs.Playfulness += dt * 0.007;
                    Needs.Curiosity += dt * 0.005;
                    break;
                case PetState.Walk:
                case PetState.InvestigateIcon:
                    Needs.Energy -= dt * 0.007 * act;
                    Needs.Curiosity -= dt * 0.006;
                    break;
                case PetState.Run:
                case PetState.ChaseCursor:
                case PetState.Jump:
                case PetState.ChaseButterfly:
                    Needs.Energy -= dt * 0.015 * act;
                    Needs.Playfulness -= dt * 0.011;
                    break;
                case PetState.PawPlay:
                case PetState.IconPlay:
                    Needs.Energy -= dt * 0.009;
                    Needs.Playfulness -= dt * 0.013;
                    break;
                default:
                    Needs.Energy += dt * 0.003;
                    Needs.Curiosity += dt * 0.012 * act;
                    Needs.Playfulness += dt * 0.007 * act;
                    break;
            }
            Needs.Affection -= dt * 0.0002;
            Needs.Clamp();
        }

        private void UpdateFalling(double dt, WorldSnapshot world, CatSettings settings, double dpi)
        {
            Vy += BaseGravity * dpi * dt;
            X += Vx * dt;
            Vx *= Math.Pow(0.30, dt);
            double nextY = Y + Vy * dt;

            double surfaceY = FindLandingSurfaceY(world, Y, nextY, settings.SitOnWindows, settings.InteractWithDesktopIcons);

            // Check distance to nearest landing surface BELOW (even further down than nextY) for parachute deployment!
            double nearestBelowY = FindNearestSurfaceBelow(world, Y, settings.SitOnWindows, settings.InteractWithDesktopIcons);
            if (settings.ParachuteOnDrop
                && (_droppedFromPickup || (Y - _dropStartY) > 150.0 * dpi)
                && _stateTimer >= 0.16
                && (nearestBelowY - Y) >= 75.0 * dpi)
            {
                _parachutePhase = 0;
                Vy = Math.Min(Vy, 140.0 * dpi);
                Vx *= 0.45;
                EnterState(PetState.ParachuteOpen, 0.36);
                return;
            }

            if (Vy >= 0 && nextY >= surfaceY)
            {
                Y = surfaceY;
                Vy = 0;
                _droppedFromPickup = false;
                EnterState(PetState.Land, 0.42);
            }
            else
            {
                Y = nextY;
            }
        }

        private void UpdateParachuteOpen(double dt, WorldSnapshot world, CatSettings settings, double dpi)
        {
            _parachutePhase += dt;
            Vy = ExpLerp(Vy, ParachuteTerminalVy * dpi, 8.0, dt);
            Vx = ExpLerp(Vx, 0.0, 4.0, dt);
            X += Vx * dt;
            double nextY = Y + Vy * dt;

            double surfaceY = FindLandingSurfaceY(world, Y, nextY, settings.SitOnWindows, settings.InteractWithDesktopIcons);
            if (nextY >= surfaceY)
            {
                Y = surfaceY;
                Vy = 0;
                Vx *= 0.25;
                _droppedFromPickup = false;
                EnterState(PetState.ParachuteLand, 0.44);
                return;
            }

            Y = nextY;
            if (_animator.IsFinished || _stateTimer >= _stateDuration)
            {
                EnterState(PetState.ParachuteGlide, 30.0);
            }
        }

        private void UpdateParachuteGlide(double dt, WorldSnapshot world, CatSettings settings, double dpi)
        {
            _parachutePhase += dt;
            Vy = ExpLerp(Vy, ParachuteTerminalVy * dpi, 5.5, dt);

            // Gentle breeze sway side-to-side like a real tiny parachute!
            double breezeVx = Math.Sin(_parachutePhase * 2.8) * ParachuteSwayAmp * dpi;
            Vx = ExpLerp(Vx, breezeVx, 2.8, dt);
            if (Math.Abs(Vx) > 12.0 * dpi) FacingRight = Vx >= 0;

            X += Vx * dt;
            double nextY = Y + Vy * dt;

            Rect bounds = settings.AllowMultiMonitor ? world.CombinedWorkArea : world.ActiveWorkArea;
            if (X < bounds.Left + 6) { X = bounds.Left + 6; Vx = Math.Abs(Vx) * 0.5; }
            else if (X + world.CatSize > bounds.Right - 6) { X = bounds.Right - world.CatSize - 6; Vx = -Math.Abs(Vx) * 0.5; }

            double surfaceY = FindLandingSurfaceY(world, Y, nextY, settings.SitOnWindows, settings.InteractWithDesktopIcons);
            if (nextY >= surfaceY)
            {
                Y = surfaceY;
                Vy = 0;
                Vx *= 0.25;
                _droppedFromPickup = false;
                EnterState(PetState.ParachuteLand, 0.44);
            }
            else
            {
                Y = nextY;
            }
        }

        private void UpdateStartleHop(double dt, WorldSnapshot world, CatSettings settings, double dpi)
        {
            Vy += BaseGravity * dpi * dt;
            X += Vx * dt;
            Vx = ExpLerp(Vx, 0.0, 4.0, dt);
            double nextY = Y + Vy * dt;

            if (Vy >= 0)
            {
                double surfaceY = FindLandingSurfaceY(world, Y, nextY, settings.SitOnWindows, settings.InteractWithDesktopIcons);
                if (nextY >= surfaceY)
                {
                    Y = surfaceY;
                    Vy = 0;
                    EnterState(PetState.IdleSit, NextRange(1.6, 3.0));
                    return;
                }
            }
            Y = nextY;
        }

        private void UpdateJump(double dt, WorldSnapshot world, CatSettings settings, double dpi)
        {
            Vy += BaseGravity * dpi * dt;
            X += Vx * dt;
            double nextY = Y + Vy * dt;

            if (Vy >= 0)
            {
                double surfaceY = FindLandingSurfaceY(world, Y, nextY, settings.SitOnWindows, settings.InteractWithDesktopIcons);
                if (nextY >= surfaceY)
                {
                    Y = surfaceY;
                    Vy = 0;

                    // If we jumped up intending to play on a desktop icon/folder, start playing right away!
                    if (_targetIcon.HasValue)
                    {
                        var icon = _targetIcon.Value;
                        double iconStandY = GetIconStandY(icon, world.CatSize);
                        double catMidX = X + world.CatSize * 0.5;
                        if (Math.Abs(Y - iconStandY) <= 22.0 * dpi && Math.Abs(catMidX - icon.Center.X) <= icon.Bounds.Width * 0.75)
                        {
                            StartIconPlayBehavior();
                            return;
                        }
                    }

                    EnterState(PetState.Land, 0.36);
                    return;
                }

                // Transition to fall only on steep long drops (e.g. off a high ledge), never on short hops.
                double nearestBelow = FindNearestSurfaceBelow(world, Y, settings.SitOnWindows, settings.InteractWithDesktopIcons);
                if (Vy > 180.0 * dpi && (nearestBelow - Y) > 80.0 * dpi)
                {
                    Y = nextY;
                    EnterState(PetState.Falling, 10.0);
                    return;
                }
            }
            Y = nextY;
        }

        private void UpdateIdle(double dt, WorldSnapshot world, CatSettings settings, double floorY, bool onElevatedPerch, double dpi)
        {
            SmoothBrake(dt);
            Y = ExpLerp(Y, floorY, 16.0, dt);

            if (world.UserIdleSeconds > 180 && !_wasUserIdleNapping && _stateTimer > 2.0)
            {
                _wasUserIdleNapping = true;
                _pendingSleepAfterYawn = true;
                EnterState(PetState.Yawn, 1.15);
                return;
            }

            double catCenterX = X + world.CatSize * 0.5;
            double catCenterY = Y + world.CatSize * 0.5;
            double dx = world.CursorPosition.X - catCenterX;
            double dy = world.CursorPosition.Y - catCenterY;
            double dist = Math.Sqrt(dx * dx + dy * dy);

            if (settings.ChaseCursor && dist < 240 * dpi && world.CursorSpeed > 45 * dpi)
            {
                FacingRight = dx >= 0;
                if (_cursorChaseCooldown <= 0 && dist > 55 * dpi && dist < 340 * dpi
                    && Math.Abs(dy) < 160 * dpi
                    && Needs.Energy > 0.28
                    && _rng.NextDouble() < (0.05 * settings.ActivityLevel + Needs.Playfulness * 0.03) * (dt * 12.0))
                {
                    EnterState(PetState.ChaseCursor, NextRange(3.0, 5.5));
                    return;
                }
            }

            _microBehaviorTimer -= dt;
            if (_microBehaviorTimer <= 0)
            {
                _microBehaviorTimer = NextRange(2.4, 5.2);
                double roll = _rng.NextDouble();
                if (roll < 0.30) _animator.Play("idle_blink", true);
                else if (roll < 0.54) _animator.Play("idle_ear_twitch", true);
                else if (roll < 0.76) _animator.Play("idle_look", true);
                else _animator.Play("sit_groom", true);
            }
            else if (_animator.IsFinished && _animator.CurrentClipName != "idle_sit")
            {
                _animator.Play("idle_sit");
            }

            if (_stateTimer >= _stateDuration)
            {
                PickNextAutonomousBehavior(world, settings, onElevatedPerch, dpi);
            }
        }

        private void UpdateLocomotion(double dt, WorldSnapshot world, CatSettings settings, double floorY,
            bool onWindowLedge, bool onIconPerch, double dpi, double spriteScale)
        {
            Y = ExpLerp(Y, floorY, 16.0, dt);

            // Smoothly step down Run -> Walk instead of snapping directly from gallop to sitting.
            if (State == PetState.Run && (_stateTimer >= _stateDuration
                || (_hasTarget && Math.Abs(_targetX - X) <= 95.0 * spriteScale)))
            {
                State = PetState.Walk;
                _animator.Play("walk");
                _stateTimer = 0;
                _stateDuration = 1.4;
                _stoppingToSit = !_hasTarget;
            }

            if (State == PetState.Walk)
            {
                if (!_stoppingToSit && _stateTimer >= _stateDuration)
                {
                    _stoppingToSit = true;
                    _hasTarget = false;
                }

                if (_stoppingToSit)
                {
                    Vx = ExpLerp(Vx, 0.0, 7.5, dt);
                    X += Vx * dt;
                    if (Math.Abs(Vx) < 7.0 * spriteScale)
                    {
                        Vx = 0;
                        _stoppingToSit = false;
                        if (Needs.Energy < 0.25 && _rng.NextDouble() < 0.55)
                        {
                            _pendingSleepAfterYawn = true;
                            EnterState(PetState.Yawn, 1.15);
                        }
                        else
                        {
                            EnterState(PetState.IdleSit, NextRange(2.2, 5.4));
                        }
                        return;
                    }
                }
                else
                {
                    double maxSpeed = BaseWalkSpriteSpeed * spriteScale * settings.SpeedMultiplier * _paceFactor;
                    double targetVx = (FacingRight ? 1.0 : -1.0) * maxSpeed;
                    double absDiff = double.MaxValue;

                    if (_hasTarget)
                    {
                        double diff = _targetX - X;
                        absDiff = Math.Abs(diff);
                        if (absDiff <= 3.5 * spriteScale)
                        {
                            Vx = 0;
                            _hasTarget = false;
                            EnterState(PetState.IdleSit, NextRange(2.2, 5.0));
                            return;
                        }
                        double slow = Math.Clamp(absDiff / (42.0 * spriteScale), 0.16, 1.0);
                        double dir = Math.Sign(diff);
                        FacingRight = dir >= 0;
                        targetVx = dir * maxSpeed * slow;
                    }

                    if (absDiff > 30.0 * spriteScale)
                        targetVx *= 1.0 + 0.08 * Math.Sin(_stridePhase * 2.0 * Math.PI);

                    double prevDiffSign = _hasTarget ? Math.Sign(_targetX - X) : 0;
                    Vx = ExpLerp(Vx, targetVx, 4.8, dt);
                    X += Vx * dt;
                    if (_hasTarget && Math.Sign(_targetX - X) != prevDiffSign && Math.Abs(_targetX - X) < 20.0 * spriteScale)
                    {
                        X = _targetX;
                        Vx = 0;
                        _hasTarget = false;
                        EnterState(PetState.IdleSit, NextRange(2.2, 5.0));
                        return;
                    }
                }
            }
            else
            {
                double maxSpeed = BaseRunSpriteSpeed * spriteScale * settings.SpeedMultiplier * _paceFactor;
                double targetVx = (FacingRight ? 1.0 : -1.0) * maxSpeed;
                if (_hasTarget)
                {
                    double diff = _targetX - X;
                    double dir = Math.Sign(diff);
                    FacingRight = dir >= 0;
                    targetVx = dir * maxSpeed;
                }
                Vx = ExpLerp(Vx, targetVx, 6.0, dt);
                X += Vx * dt;
            }

            // Curious edge pause instead of instant Pong-bounce
            Rect bounds = settings.AllowMultiMonitor ? world.CombinedWorkArea : world.ActiveWorkArea;
            if (X <= bounds.Left + 4)
            {
                X = bounds.Left + 4;
                Vx = 0; _hasTarget = false; _stoppingToSit = false;
                FacingRight = true;
                EnterState(PetState.IdleSit, NextRange(0.65, 1.35));
                _animator.Play("idle_look", true);
                return;
            }
            if (X + world.CatSize >= bounds.Right - 4)
            {
                X = bounds.Right - world.CatSize - 4;
                Vx = 0; _hasTarget = false; _stoppingToSit = false;
                FacingRight = false;
                EnterState(PetState.IdleSit, NextRange(0.65, 1.35));
                _animator.Play("idle_look", true);
                return;
            }

            if (onWindowLedge && TryGetCurrentWindowLedge(world, out Rect ledge))
            {
                if (X < ledge.Left + 4 || X + world.CatSize > ledge.Right - 4)
                {
                    if (_rng.NextDouble() < 0.62)
                    {
                        bool hitLeft = X < ledge.Left + 4;
                        X = Math.Clamp(X, ledge.Left + 4, Math.Max(ledge.Left + 4, ledge.Right - world.CatSize - 4));
                        Vx = 0; _hasTarget = false; _stoppingToSit = false;
                        FacingRight = hitLeft;
                        EnterState(PetState.IdleSit, NextRange(0.65, 1.35));
                        _animator.Play("idle_look", true);
                        return;
                    }
                    else
                    {
                        Vx = (FacingRight ? 1 : -1) * 90 * dpi;
                        Vy = -170 * dpi;
                        _droppedFromPickup = settings.ParachuteOnDrop && _rng.NextDouble() < 0.65;
                        _dropStartY = Y;
                        EnterState(PetState.Jump, 3.0);
                        return;
                    }
                }
            }
            else if (onIconPerch)
            {
                // On a narrow folder/icon perch, hop down gracefully instead of running in place!
                Vx = (FacingRight ? 1 : -1) * 80 * dpi;
                Vy = -165 * dpi;
                double taskbarY = world.ActiveWorkArea.Bottom - world.CatSize + FootOffset(world.CatSize);
                if (settings.ParachuteOnDrop && (taskbarY - Y) > 120 * dpi && _rng.NextDouble() < 0.65)
                {
                    _droppedFromPickup = true;
                    _dropStartY = Y;
                }
                EnterState(PetState.Jump, 3.0);
                return;
            }
        }

        private void UpdateChaseCursor(double dt, WorldSnapshot world, CatSettings settings, double floorY, double dpi, double spriteScale)
        {
            Y = ExpLerp(Y, floorY, 16.0, dt);
            double diffX = world.CursorPosition.X - (X + world.CatSize * 0.5);
            double diffY = world.CursorPosition.Y - (Y + world.CatSize * 0.5);
            double absDiffX = Math.Abs(diffX);

            if (absDiffX < 32 * dpi && Math.Abs(diffY) < 90 * dpi)
            {
                Vx = 0;
                FacingRight = diffX >= 0;
                _cursorChaseCooldown = NextRange(6.0, 12.0);
                _pawPlayRemaining = NextRange(1.4, 2.6);
                EnterState(PetState.PawPlay, _pawPlayRemaining);
                return;
            }

            if (_stateTimer >= _stateDuration || Math.Abs(diffY) > 260 * dpi)
            {
                _cursorChaseCooldown = NextRange(5.0, 10.0);
                State = PetState.Walk;
                _animator.Play("walk");
                _stateTimer = 0;
                _stateDuration = 1.0;
                _stoppingToSit = true;
                return;
            }

            FacingRight = diffX >= 0;
            double slow = Math.Clamp(absDiffX / (60.0 * spriteScale), 0.30, 1.0);
            double targetVx = Math.Sign(diffX) * BaseRunSpriteSpeed * 0.92 * spriteScale * settings.SpeedMultiplier * slow;
            Vx = ExpLerp(Vx, targetVx, 6.0, dt);
            X += Vx * dt;
        }

        private void UpdateInvestigateIcon(double dt, WorldSnapshot world, CatSettings settings, double floorY, double dpi, double spriteScale)
        {
            Y = ExpLerp(Y, floorY, 16.0, dt);

            if (!_targetIcon.HasValue)
            {
                Vx = 0;
                EnterState(PetState.IdleSit, 2.0);
                return;
            }

            DesktopIconInfo icon = _targetIcon.Value;
            double diffX = icon.Center.X - (X + world.CatSize * 0.5);
            double absDiffX = Math.Abs(diffX);
            double iconStandY = GetIconStandY(icon, world.CatSize);
            double dyAbove = Y - iconStandY;

            // Close enough horizontally to interact or leap onto the folder/icon!
            if (absDiffX <= 62 * dpi)
            {
                Vx = 0;
                FacingRight = diffX >= 0;
                _hasTarget = false;

                if (dyAbove > 22 * dpi)
                {
                    // Crouch & butt-wiggle before hopping right up onto the folder/icon!
                    _pendingIconJump = true;
                    EnterState(PetState.PounceCrouch, 0.65);
                    return;
                }

                StartIconPlayBehavior();
                return;
            }

            if (_stateTimer >= _stateDuration)
            {
                _iconPlayCooldown = NextRange(8.0, 16.0);
                _targetIcon = null;
                State = PetState.Walk;
                _animator.Play("walk");
                _stateTimer = 0;
                _stateDuration = 1.0;
                _stoppingToSit = true;
                return;
            }

            FacingRight = diffX >= 0;
            double slow = Math.Clamp(absDiffX / (42.0 * spriteScale), 0.22, 1.0);
            double targetVx = Math.Sign(diffX) * BaseWalkSpriteSpeed * 1.12 * spriteScale * settings.SpeedMultiplier * slow;
            if (absDiffX > 30.0 * spriteScale)
                targetVx *= 1.0 + 0.08 * Math.Sin(_stridePhase * 2.0 * Math.PI);
            Vx = ExpLerp(Vx, targetVx, 4.8, dt);
            X += Vx * dt;
        }

        private void UpdatePounceCrouch(double dt, WorldSnapshot world, CatSettings settings, double floorY, double dpi)
        {
            SmoothBrake(dt);
            Y = ExpLerp(Y, floorY, 16.0, dt);

            if (_stateTimer < _stateDuration) return;

            if (_pendingAutoJump)
            {
                _pendingAutoJump = false;
                Vx = _pendingJumpVx;
                Vy = _pendingJumpVy;
                EnterState(PetState.Jump, 2.5);
                return;
            }

            if (_pendingIconJump && _targetIcon.HasValue)
            {
                _pendingIconJump = false;
                DesktopIconInfo icon = _targetIcon.Value;
                double iconStandY = GetIconStandY(icon, world.CatSize);
                double targetCenterX = icon.Center.X - world.CatSize * 0.5;
                double dx = targetCenterX - X;
                double dy = Math.Max(30 * dpi, Y - iconStandY + 34 * dpi);
                double g = BaseGravity * dpi;

                FacingRight = dx >= 0;
                double jumpVy = Math.Clamp(Math.Sqrt(2.0 * g * dy), 260 * dpi, 760 * dpi);
                double airTime = Math.Max(0.28, jumpVy / g);
                Vx = Math.Clamp(dx / (airTime * 1.45), -240 * dpi, 240 * dpi);
                Vy = -jumpVy;
                EnterState(PetState.Jump, 2.8);
                return;
            }

            EnterState(PetState.IdleSit, 2.0);
        }

        private void StartIconPlayBehavior()
        {
            Vx = 0;
            _iconPlayCooldown = NextRange(12.0, 24.0);
            _targetIcon = null;
            double roll = _rng.NextDouble();

            if (roll < 0.35)
                EnterState(PetState.IconPlay, NextRange(2.2, 3.8));
            else if (roll < 0.60)
                EnterState(PetState.PeekHide, NextRange(2.5, 4.2));
            else if (roll < 0.80)
                EnterState(PetState.LoafSit, NextRange(5.0, 9.0));
            else if (roll < 0.90)
                EnterState(PetState.ChaseButterfly, NextRange(2.8, 4.5));
            else
            {
                _pendingSleepAfterYawn = true;
                EnterState(PetState.Yawn, 1.15);
            }
        }

        private void UpdateSleeping(WorldSnapshot world)
        {
            if (_wasUserIdleNapping && world.UserIdleSeconds < 2.0 && _stateTimer > 5.0)
            {
                _wasUserIdleNapping = false;
                EnterState(PetState.WakeStretch, 1.8);
                return;
            }
            if (!_pendingWakeStretch && _stateTimer >= _stateDuration && Needs.Energy >= 0.85)
            {
                EnterState(PetState.WakeStretch, 1.8);
            }
        }

        private void PickNextAutonomousBehavior(WorldSnapshot world, CatSettings settings, bool onElevatedPerch, double dpi)
        {
            double sleepWeight = Needs.Energy < 0.30 ? 4.0 : (Needs.Energy < 0.50 ? 1.4 : 0.35);
            double loafWeight = 1.25 * (1.2 - settings.ActivityLevel * 0.4);
            double walkWeight = 2.4 * (0.5 + settings.ActivityLevel);
            double runWeight = (Needs.Energy > 0.45 ? 0.9 : 0.1) * (0.4 + Needs.Playfulness) * settings.ActivityLevel;
            double stretchWeight = 0.9;
            double jumpWeight = (Needs.Energy > 0.40 ? 0.75 : 0.1) * settings.ActivityLevel;
            double butterflyWeight = (Needs.Energy > 0.35 ? 0.85 : 0.15) * (0.5 + Needs.Playfulness);
            double peekWeight = 0.7;
            double rollWeight = Needs.Affection > 0.55 ? 0.75 : 0.2;
            double yarnWeight = 0.75 * (0.5 + Needs.Playfulness);
            double iconWeight = (settings.InteractWithDesktopIcons
                                && _iconPlayCooldown <= 0
                                && world.VisibleDesktopIcons.Count > 0
                                && !onElevatedPerch)
                                ? (2.2 * (0.5 + Needs.Curiosity)) : 0.0;
            double idleMoreWeight = 1.1 * (1.2 - settings.ActivityLevel * 0.6);

            double total = sleepWeight + loafWeight + walkWeight + runWeight + stretchWeight + jumpWeight
                         + butterflyWeight + peekWeight + rollWeight + yarnWeight + iconWeight + idleMoreWeight;
            double roll = _rng.NextDouble() * total;

            if ((roll -= sleepWeight) < 0) { _pendingSleepAfterYawn = true; EnterState(PetState.Yawn, 1.15); return; }
            if ((roll -= loafWeight) < 0) { EnterState(PetState.LoafSit, NextRange(4.5, 9.0)); return; }
            if ((roll -= stretchWeight) < 0) { EnterState(PetState.Stretch, 1.6); return; }
            if ((roll -= butterflyWeight) < 0) { EnterState(PetState.ChaseButterfly, NextRange(2.8, 4.6)); return; }
            if ((roll -= peekWeight) < 0) { EnterState(PetState.PeekHide, NextRange(2.2, 3.8)); return; }
            if ((roll -= rollWeight) < 0) { EnterState(PetState.RollBelly, NextRange(2.6, 4.0)); return; }
            if ((roll -= yarnWeight) < 0) { _pawPlayRemaining = NextRange(2.0, 3.4); EnterState(PetState.PawPlay, _pawPlayRemaining); return; }
            if ((roll -= iconWeight) < 0 && TryPickReachableIcon(world, dpi, preferFolders: false, out DesktopIconInfo icon))
            {
                _targetIcon = icon;
                _targetX = icon.Center.X;
                _hasTarget = true;
                FacingRight = _targetX >= X;
                EnterState(PetState.InvestigateIcon, NextRange(7.0, 12.0));
                return;
            }
            if ((roll -= jumpWeight) < 0)
            {
                Vx = 0;
                _pendingAutoJump = true;
                if (settings.SitOnWindows && TryFindNearbyWindowLedgeToJump(world, dpi, out double lx, out double ly))
                {
                    FacingRight = lx >= X;
                    _pendingJumpVx = Math.Clamp((lx - X) * 1.4, -180 * dpi, 180 * dpi);
                    _pendingJumpVy = -Math.Clamp(Math.Sqrt(2 * BaseGravity * dpi * Math.Max(40 * dpi, (Y - ly) + 35 * dpi)), 260 * dpi, 560 * dpi);
                }
                else
                {
                    _pendingJumpVx = (FacingRight ? 1 : -1) * NextRange(65, 120) * dpi;
                    _pendingJumpVy = -NextRange(220, 310) * dpi;
                }
                EnterState(PetState.PounceCrouch, NextRange(0.28, 0.40));
                return;
            }
            if ((roll -= runWeight) < 0)
            {
                _paceFactor = NextRange(0.92, 1.15);
                PickWanderTarget(world, settings.AllowMultiMonitor, 220 * dpi, 520 * dpi);
                EnterState(PetState.Run, NextRange(1.8, 3.6));
                return;
            }
            if ((roll -= walkWeight) < 0)
            {
                _paceFactor = NextRange(0.82, 1.16);
                PickWanderTarget(world, settings.AllowMultiMonitor, 90 * dpi, 360 * dpi);
                EnterState(PetState.Walk, NextRange(2.6, 6.5));
                return;
            }

            EnterState(PetState.IdleSit, NextRange(3.0, 6.5));
        }

        private void PickWanderTarget(WorldSnapshot world, bool allowMultiMonitor, double minDist, double maxDist)
        {
            Rect bounds = allowMultiMonitor ? world.CombinedWorkArea : world.ActiveWorkArea;
            double dir = _rng.NextDouble() < 0.5 ? -1.0 : 1.0;
            double dist = NextRange(minDist, maxDist);
            double candidate = X + dir * dist;
            if (candidate < bounds.Left + 16 || candidate + world.CatSize > bounds.Right - 16)
                candidate = X - dir * dist;
            candidate = Math.Clamp(candidate, bounds.Left + 16, Math.Max(bounds.Left + 16, bounds.Right - world.CatSize - 16));

            if (allowMultiMonitor && world.AllWorkAreas.Count > 1)
            {
                double catCenter = candidate + world.CatSize * 0.5;
                for (int i = 0; i < world.AllWorkAreas.Count; i++)
                {
                    Rect m = world.AllWorkAreas[i];
                    if (catCenter >= m.Left && catCenter <= m.Right)
                    {
                        candidate = Math.Clamp(candidate, m.Left + 12, Math.Max(m.Left + 12, m.Right - world.CatSize - 12));
                        break;
                    }
                }
            }

            _targetX = candidate;
            _hasTarget = true;
            FacingRight = _targetX >= X;
        }

        private bool TryPickReachableIcon(WorldSnapshot world, double dpi, bool preferFolders, out DesktopIconInfo chosen)
        {
            chosen = default;
            int count = world.VisibleDesktopIcons.Count;
            if (count == 0) return false;

            double maxJumpHeight = 320.0 * dpi;
            double bestScore = double.MinValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                var info = world.VisibleDesktopIcons[i];
                double iconStandY = GetIconStandY(info, world.CatSize);
                double dy = Y - iconStandY;
                double dx = Math.Abs(info.Center.X - (X + world.CatSize * 0.5));

                double score = _rng.NextDouble() * 4.0;
                if (info.IsFolder) score += preferFolders ? 5.0 : 1.6;
                if (dy >= -30 * dpi && dy <= maxJumpHeight) score += 2.5;
                if (dx < 600 * dpi) score += 1.5;

                if (!found || score > bestScore)
                {
                    bestScore = score;
                    chosen = info;
                    found = true;
                }
            }
            return found;
        }

        private static double GetIconStandY(DesktopIconInfo icon, double catSize) =>
            icon.Bounds.Top - catSize + FootOffset(catSize);

        private bool TryFindNearbyWindowLedgeToJump(WorldSnapshot world, double dpi, out double ledgeX, out double ledgeY)
        {
            ledgeX = 0; ledgeY = 0;
            double foot = FootOffset(world.CatSize);
            foreach (var r in world.WindowLedges)
            {
                double topY = r.Top - world.CatSize + foot;
                double dy = Y - topY;
                if (dy > 35 * dpi && dy < 230 * dpi && X + world.CatSize >= r.Left - 80 * dpi && X <= r.Right + 80 * dpi)
                {
                    ledgeX = Math.Clamp(X + NextRange(-50 * dpi, 50 * dpi), r.Left + 16, Math.Max(r.Left + 16, r.Right - world.CatSize - 16));
                    ledgeY = topY;
                    return true;
                }
            }
            return false;
        }

        private bool TryGetCurrentWindowLedge(WorldSnapshot world, out Rect match)
        {
            match = Rect.Empty;
            double foot = FootOffset(world.CatSize);
            double catFootY = Y + world.CatSize - foot;
            double catMidX = X + world.CatSize * 0.5;
            foreach (var r in world.WindowLedges)
            {
                if (catMidX >= r.Left && catMidX <= r.Right && Math.Abs(catFootY - r.Top) <= 14)
                {
                    match = r;
                    return true;
                }
            }
            return false;
        }

        private double FindSupportingSurfaceY(WorldSnapshot world, bool sitOnWindows, bool sitOnIcons,
            out bool onWindowLedge, out bool onIconPerch)
        {
            onWindowLedge = false;
            onIconPerch = false;
            double foot = FootOffset(world.CatSize);
            double taskbarFloorY = world.ActiveWorkArea.Bottom - world.CatSize + foot;
            double catMidX = X + world.CatSize * 0.5;
            double catFootY = Y + world.CatSize - foot;

            if (sitOnWindows)
            {
                foreach (var r in world.WindowLedges)
                {
                    if (catMidX >= r.Left + 4 && catMidX <= r.Right - 4 && Math.Abs(catFootY - r.Top) <= 14)
                    {
                        onWindowLedge = true;
                        return r.Top - world.CatSize + foot;
                    }
                }
            }

            if (sitOnIcons)
            {
                foreach (var icon in world.VisibleDesktopIcons)
                {
                    if (catMidX >= icon.Bounds.Left - 8 && catMidX <= icon.Bounds.Right + 8
                        && Math.Abs(catFootY - icon.Bounds.Top) <= 14)
                    {
                        onIconPerch = true;
                        return icon.Bounds.Top - world.CatSize + foot;
                    }
                }
            }

            return taskbarFloorY;
        }

        private double FindLandingSurfaceY(WorldSnapshot world, double prevY, double nextY, bool sitOnWindows, bool sitOnIcons)
        {
            double foot = FootOffset(world.CatSize);
            double bestY = world.ActiveWorkArea.Bottom - world.CatSize + foot;
            double catMidX = X + world.CatSize * 0.5;

            if (sitOnWindows)
            {
                foreach (var r in world.WindowLedges)
                {
                    if (catMidX >= r.Left + 8 && catMidX <= r.Right - 8)
                    {
                        double ledgeStandY = r.Top - world.CatSize + foot;
                        if (prevY <= ledgeStandY + 12 && nextY >= ledgeStandY && ledgeStandY < bestY)
                            bestY = ledgeStandY;
                    }
                }
            }

            if (sitOnIcons)
            {
                foreach (var icon in world.VisibleDesktopIcons)
                {
                    if (catMidX >= icon.Bounds.Left - 6 && catMidX <= icon.Bounds.Right + 6)
                    {
                        double iconStandY = icon.Bounds.Top - world.CatSize + foot;
                        if (prevY <= iconStandY + 12 && nextY >= iconStandY && iconStandY < bestY)
                            bestY = iconStandY;
                    }
                }
            }

            return bestY;
        }

        private double FindNearestSurfaceBelow(WorldSnapshot world, double currentY, bool sitOnWindows, bool sitOnIcons)
        {
            double foot = FootOffset(world.CatSize);
            double bestY = world.ActiveWorkArea.Bottom - world.CatSize + foot;
            double catMidX = X + world.CatSize * 0.5;

            if (sitOnWindows)
            {
                foreach (var r in world.WindowLedges)
                {
                    if (catMidX >= r.Left + 8 && catMidX <= r.Right - 8)
                    {
                        double y = r.Top - world.CatSize + foot;
                        if (y >= currentY && y < bestY) bestY = y;
                    }
                }
            }

            if (sitOnIcons)
            {
                foreach (var icon in world.VisibleDesktopIcons)
                {
                    if (catMidX >= icon.Bounds.Left - 6 && catMidX <= icon.Bounds.Right + 6)
                    {
                        double y = icon.Bounds.Top - world.CatSize + foot;
                        if (y >= currentY && y < bestY) bestY = y;
                    }
                }
            }

            return bestY;
        }

        private void ClampToMonitors(WorldSnapshot world, bool allowMultiMonitor)
        {
            Rect bounds = allowMultiMonitor ? world.CombinedWorkArea : world.ActiveWorkArea;
            if (bounds.Width <= 0) return;

            X = Math.Clamp(X, bounds.Left, Math.Max(bounds.Left, bounds.Right - world.CatSize));

            double maxFloor = world.ActiveWorkArea.Bottom - world.CatSize + FootOffset(world.CatSize);
            if (State != PetState.Jump && Y > maxFloor + 24)
                Y = maxFloor;
            if (Y < world.ActiveWorkArea.Top)
            {
                Y = world.ActiveWorkArea.Top;
                if (Vy < 0) Vy = 0;
            }
        }

        private void EnterState(PetState newState, double duration)
        {
            State = newState;
            _stateTimer = 0;
            _stateDuration = duration;

            switch (newState)
            {
                case PetState.IdleSit:
                    _microBehaviorTimer = NextRange(1.8, 4.0);
                    _animator.Play("idle_sit");
                    break;
                case PetState.Walk:
                case PetState.InvestigateIcon: _animator.Play("walk"); break;
                case PetState.Run:
                case PetState.ChaseCursor: _animator.Play("run"); break;
                case PetState.Jump: _animator.Play("jump", true); break;
                case PetState.Land: _animator.Play("land", true); break;
                case PetState.Falling: _animator.Play("fall"); break;
                case PetState.ParachuteOpen: _animator.Play("parachute_open", true); break;
                case PetState.ParachuteGlide: _animator.Play("parachute_glide"); break;
                case PetState.ParachuteLand: _animator.Play("parachute_land", true); break;
                case PetState.Stretch: _animator.Play("stretch", true); break;
                case PetState.Yawn: _animator.Play("yawn", true); break;
                case PetState.SleepCurl: _animator.Play("sleep_curl", true); break;
                case PetState.Sleeping: _animator.Play("sleep_loop"); break;
                case PetState.WakeStretch: _animator.Play("wake_stretch", true); break;
                case PetState.LoafSit: _animator.Play("loaf_sit"); break;
                case PetState.PawPlay: _animator.Play("paw_play", true); break;
                case PetState.ChaseButterfly: _animator.Play("chase_butterfly"); break;
                case PetState.PounceCrouch: _animator.Play("pounce_crouch"); break;
                case PetState.IconPlay: _animator.Play("icon_poke"); break;
                case PetState.PeekHide: _animator.Play("peek_hide"); break;
                case PetState.RollBelly: _animator.Play("roll_belly"); break;
                case PetState.EatTreat: _animator.Play("eat_treat"); break;
                case PetState.StartleHop: _animator.Play("startle_hop", true); break;
                case PetState.PickedUp: _animator.Play("picked_up"); break;
                case PetState.Petted: _animator.Play("petted_happy", true); break;
            }
        }

        private static double ExpLerp(double current, double target, double speed, double dt)
        {
            double t = 1.0 - Math.Exp(-speed * dt);
            return current + (target - current) * t;
        }

        private double NextRange(double min, double max) => min + _rng.NextDouble() * (max - min);
    }
}
