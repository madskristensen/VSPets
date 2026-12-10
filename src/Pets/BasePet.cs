using VSPets.Animation;
using VSPets.Models;
using VSPets.Options;

namespace VSPets.Pets
{
    /// <summary>
    /// Base implementation for all pet types.
    /// Contains common behavior and state machine logic.
    /// </summary>
    public abstract class BasePet : IPet
    {
        private readonly Random _random = new();
        private PetState _currentState;
        private PetDirection _direction;
        private double _x;
        private double _y;
        private double _stateTimer;
        private double _stateDuration;
        private PetState? _returnToState;

        // Idle animation state
        private double _breathingPhase;
        private double _idleMotionPhase;
        private readonly double _idleMotionPhaseOffset;
        private double _nextBehaviorTime;
        private bool _isDoingBehavior;
        private string _currentBehavior;
        private double _behaviorEndTime; // Timer to end current behavior

        // Frame animation state
        private int _currentFrame;
        private double _frameTimer;
        private int _frameCount;
        private double _frameDuration;

        // Transition smoothing for visual easing between locomotion states
        private bool _isStateTransitionActive;
        private double _stateTransitionTimer;

        // Edge exit/re-entry state
        private bool _hasExitedScreen;

        // Dragging state
        private bool _isDragging;

        // Per-pet randomization factors (set once at creation for uniqueness)
        private readonly double _speedVariation;      // 0.8 to 1.2 multiplier
        private readonly double _stateTimeVariation;  // 0.7 to 1.3 multiplier
        private readonly double _exitChanceVariation; // Varies exit probability

        // Movement speeds (pixels per second)
        private const double _walkSpeed = 30;
        private const double _runSpeed = 80;

        // State durations (seconds)
        private const double _minIdleDuration = 2.0;
        private const double _maxIdleDuration = 8.0;
        private const double _minWalkDuration = 3.0;
        private const double _maxWalkDuration = 10.0;
        private const double _minRunDuration = 2.0;
        private const double _maxRunDuration = 5.0;
        private const double _happyDuration = 1.5;

        // Idle animation settings
        private const double _breathingSpeed = 1.5; // cycles per second
        private const double _breathingAmplitude = 0.03; // scale variation
        private const double _minBehaviorInterval = 5.0;
        private const double _maxBehaviorInterval = 15.0;

        public Guid Id { get; } = Guid.NewGuid();
        public string Name { get; set; }
        public abstract PetType PetType { get; }
        public PetColor Color { get; }
        public PetSize Size { get; set; } = PetSize.Small;

        /// <summary>
        /// Gets the natural, characteristic speed of this pet type.
        /// Override in derived classes to give each animal its own default speed.
        /// </summary>
        public virtual PetSpeed NaturalSpeed => PetSpeed.Normal;

        /// <summary>
        /// Duration in seconds for locomotion state transition smoothing.
        /// </summary>
        public virtual double TransitionDurationSeconds => 0.18;

        /// <summary>
        /// Visual transition intensity multiplier for locomotion state changes.
        /// </summary>
        public virtual double TransitionIntensity => 1.0;

        public PetState CurrentState => _currentState;

        /// <summary>
        /// Gets the current state (alias for CurrentState for convenience).
        /// </summary>
        public PetState State => _currentState;

        /// <summary>
        /// Gets or sets the pet's current direction.
        /// Setting this also updates the sprite direction.
        /// </summary>
        public PetDirection Direction
        {
            get => _direction;
            set
            {
                if (_direction != value)
                {
                    PetDirection old = _direction;
                    _direction = value;
                    DirectionChanged?.Invoke(this, new PetDirectionChangedEventArgs
                    {
                        OldDirection = old,
                        NewDirection = value
                    });
                }
            }
        }

        /// <summary>
        /// Gets or sets the pet's X position.
        /// </summary>
        public double X
        {
            get => _x;
            set
            {
                if (Math.Abs(_x - value) > 0.001)
                {
                    var oldX = _x;
                    _x = value;
                    PositionChanged?.Invoke(this, new PetPositionChangedEventArgs
                    {
                        OldX = oldX,
                        OldY = _y,
                        NewX = _x,
                        NewY = _y
                    });
                }
            }
        }

        public double Y => _y;

        public abstract string HelloMessage { get; }
        public abstract string Emoji { get; }

        /// <summary>
        /// Indicates whether the base sprite artwork faces left by default.
        /// Most pets do; some (e.g., axolotl, bear) face right and need inverted flipping.
        /// </summary>
        public virtual bool FacesLeftByDefault => true;

        /// <summary>
        /// Current breathing animation scale (1.0 = normal).
        /// </summary>
        public double BreathingScale { get; private set; } = 1.0;

        /// <summary>
        /// Vertical bob offset for idle micro-motion.
        /// </summary>
        public double IdleBobOffset { get; private set; }

        /// <summary>
        /// Tilt angle in degrees for idle micro-motion.
        /// </summary>
        public double IdleTiltDegrees { get; private set; }

        /// <summary>
        /// Idle bob amplitude in pixels.
        /// </summary>
        public virtual double IdleBobAmplitudePixels => 1.0;

        /// <summary>
        /// Idle bob cadence in cycles per second.
        /// </summary>
        public virtual double IdleBobCyclesPerSecond => 0.55;

        /// <summary>
        /// Idle tilt amplitude in degrees.
        /// </summary>
        public virtual double IdleTiltAmplitudeDegrees => 1.5;

        /// <summary>
        /// Idle tilt cadence in cycles per second.
        /// </summary>
        public virtual double IdleTiltCyclesPerSecond => 0.35;

        /// <summary>
        /// Current behavior being performed (null if none).
        /// </summary>
        public string CurrentBehavior => _currentBehavior;

        /// <summary>
        /// Current animation frame index.
        /// </summary>
        public int CurrentFrame => _currentFrame;

        /// <summary>
        /// Normalized transition blend value (0..1) for locomotion state changes.
        /// </summary>
        public double StateTransitionBlend { get; private set; } = 1.0;

        /// <summary>
        /// Whether the pet is currently being dragged by the user.
        /// </summary>
        public bool IsDragging => _isDragging;

        public event EventHandler<PetStateChangedEventArgs> StateChanged;
        public event EventHandler<PetPositionChangedEventArgs> PositionChanged;
        public event EventHandler<PetSpeechEventArgs> Speech;
        public event EventHandler<PetBehaviorEventArgs> BehaviorTriggered;
        public event EventHandler<PetDirectionChangedEventArgs> DirectionChanged;

        /// <summary>
        /// Event fired when the animation frame changes.
        /// </summary>
        public event EventHandler<PetFrameChangedEventArgs> FrameChanged;

        protected BasePet(PetColor color, string name = null)
        {
            Color = color;
            Name = name ?? GenerateDefaultName();
            _direction = PetDirection.Right;
            _nextBehaviorTime = RandomRange(_minBehaviorInterval, _maxBehaviorInterval);

            // Initialize per-pet random variations for unique movement patterns
            _speedVariation = 0.8 + _random.NextDouble() * 0.4;       // 0.8 to 1.2
            _stateTimeVariation = 0.7 + _random.NextDouble() * 0.6;   // 0.7 to 1.3
            _exitChanceVariation = 0.15 + _random.NextDouble() * 0.3; // 0.15 to 0.45 exit probability
            _idleMotionPhaseOffset = _random.NextDouble() * Math.PI * 2;

            SetState(PetState.Idle);
        }

        /// <summary>
        /// Gets possible colors for this pet type.
        /// </summary>
        public abstract PetColor[] GetPossibleColors();

        private static readonly string[] _defaultBehaviors = ["yawn", "stretch", "look_around", "ear_twitch", "tail_wag"];

        /// <summary>
        /// Gets possible random behaviors for this pet type.
        /// </summary>
        public virtual string[] GetPossibleBehaviors()
        {
            return _defaultBehaviors;
        }

        /// <summary>
        /// Generates a default name for this pet type.
        /// </summary>
        protected abstract string GenerateDefaultName();

        public void Update(double deltaTime, double canvasWidth)
        {
            // Skip all updates when being dragged - position is controlled by user
            if (_isDragging)
            {
                // Only update breathing for a subtle "held" animation
                UpdateIdleAnimation(deltaTime);
                return;
            }

            _stateTimer += deltaTime;

            // Update frame-based animation (leg movement)
            UpdateFrameAnimation(deltaTime);
            UpdateStateTransition(deltaTime);

            // Update breathing animation (subtle scale pulsing)
            UpdateIdleAnimation(deltaTime);

            // Update random behaviors
            if (PetBehaviorSettings.EnableRandomBehaviors)
            {
                UpdateRandomBehaviors(deltaTime);
            }
            else
            {
                ResetRandomBehavior();
            }

            // Update position based on current state
            UpdateMovement(deltaTime, canvasWidth);

            // Check for state transitions
            if (_stateTimer >= _stateDuration)
            {
                TransitionToNextState();
            }
        }

        private void UpdateIdleAnimation(double deltaTime)
        {
            if (PetBehaviorSettings.EnableIdleAnimations)
            {
                UpdateBreathingAnimation(deltaTime);
            }
            else
            {
                BreathingScale = 1.0;
                IdleBobOffset = 0;
                IdleTiltDegrees = 0;
            }
        }

        private void UpdateFrameAnimation(double deltaTime)
        {
            _frameTimer += deltaTime;

            if (_frameTimer >= _frameDuration && _frameCount > 0)
            {
                _frameTimer = 0;
                var oldFrame = _currentFrame;
                _currentFrame = (_currentFrame + 1) % _frameCount;

                if (oldFrame != _currentFrame)
                {
                    FrameChanged?.Invoke(this, new PetFrameChangedEventArgs
                    {
                        Frame = _currentFrame,
                        State = _currentState
                    });
                }
            }
        }

        private void UpdateBreathingAnimation(double deltaTime)
        {
            // Only breathe when idle or sleeping
            if (_currentState == PetState.Idle || _currentState == PetState.Sleeping)
            {
                _breathingPhase += deltaTime * _breathingSpeed * 2 * Math.PI;
                if (_breathingPhase > Math.PI * 2)
                {
                    _breathingPhase -= Math.PI * 2;
                }

                // Sinusoidal breathing effect
                BreathingScale = 1.0 + Math.Sin(_breathingPhase) * _breathingAmplitude;
            }
            else
            {
                BreathingScale = 1.0;
            }

            UpdateIdleMicroMotion(deltaTime);
        }

        private void UpdateIdleMicroMotion(double deltaTime)
        {
            if (_currentState != PetState.Idle && _currentState != PetState.Sleeping)
            {
                IdleBobOffset = 0;
                IdleTiltDegrees = 0;
                return;
            }

            _idleMotionPhase += deltaTime;
            var bobPhase = (_idleMotionPhase * IdleBobCyclesPerSecond * 2 * Math.PI) + _idleMotionPhaseOffset;
            var tiltPhase = (_idleMotionPhase * IdleTiltCyclesPerSecond * 2 * Math.PI) + (_idleMotionPhaseOffset * 0.7);
            var behaviorDampening = _isDoingBehavior ? 0.6 : 1.0;

            IdleBobOffset = Math.Sin(bobPhase) * IdleBobAmplitudePixels * behaviorDampening;
            IdleTiltDegrees = Math.Sin(tiltPhase) * IdleTiltAmplitudeDegrees * behaviorDampening;
        }

        private void UpdateStateTransition(double deltaTime)
        {
            if (!_isStateTransitionActive)
            {
                StateTransitionBlend = 1.0;
                return;
            }

            _stateTransitionTimer += deltaTime;
            var transitionDuration = Math.Max(0.01, TransitionDurationSeconds);
            var progress = Math.Min(1.0, _stateTransitionTimer / transitionDuration);
            // Smoothstep for eased-in/out blend progression.
            StateTransitionBlend = progress * progress * (3 - 2 * progress);

            if (progress >= 1.0)
            {
                _isStateTransitionActive = false;
                StateTransitionBlend = 1.0;
            }
        }

        private void UpdateRandomBehaviors(double deltaTime)
        {
            // Only trigger behaviors when idle
            if (_currentState != PetState.Idle)
            {
                _isDoingBehavior = false;
                _currentBehavior = null;
                _behaviorEndTime = 0;
                return;
            }

            // Check if current behavior should end
            if (_isDoingBehavior && _behaviorEndTime > 0)
            {
                _behaviorEndTime -= deltaTime;
                if (_behaviorEndTime <= 0)
                {
                    _isDoingBehavior = false;
                    _currentBehavior = null;
                }
                return;
            }

            _nextBehaviorTime -= deltaTime;

            if (_nextBehaviorTime <= 0 && !_isDoingBehavior)
            {
                // Trigger a random behavior
                var behaviors = GetPossibleBehaviors();
                if (behaviors.Length > 0)
                {
                    _currentBehavior = behaviors[_random.Next(behaviors.Length)];
                    _isDoingBehavior = true;
                    _behaviorEndTime = GetBehaviorDuration(_currentBehavior) / 1000.0; // Convert ms to seconds

                    // Emit the behavior for visual feedback
                    BehaviorTriggered?.Invoke(this, new PetBehaviorEventArgs
                    {
                        Behavior = _currentBehavior,
                        DurationMs = GetBehaviorDuration(_currentBehavior)
                    });

                    // Show speech bubble for some behaviors
                    var speech = GetBehaviorSpeech(_currentBehavior);
                    if (!string.IsNullOrEmpty(speech))
                    {
                        Speech?.Invoke(this, new PetSpeechEventArgs
                        {
                            Message = speech,
                            DurationMs = 1500
                        });
                    }
                }

                // Reset timer for next behavior
                _nextBehaviorTime = RandomRange(_minBehaviorInterval, _maxBehaviorInterval);
            }
        }

        private void ResetRandomBehavior()
        {
            _isDoingBehavior = false;
            _currentBehavior = null;
            _behaviorEndTime = 0;
        }

        protected virtual int GetBehaviorDuration(string behavior)
        {
            return behavior switch
            {
                "yawn" => 2000,
                "stretch" => 1500,
                "look_around" => 2500,
                "ear_twitch" => 500,
                "tail_wag" => 1000,
                _ => 1000
            };
        }

        protected virtual string GetBehaviorSpeech(string behavior)
        {
            return behavior switch
            {
                "yawn" => "🥱",
                "stretch" => "😌",
                "look_around" => "👀",
                "ear_twitch" => "🐾",
                "tail_wag" => "😊",
                _ => null
            };
        }

        private void UpdateMovement(double deltaTime, double canvasWidth)
        {
            var oldX = _x;
            var oldY = _y;
            var speedMultiplier = GetSpeedMultiplier();

            // Apply per-pet speed variation for unique movement
            var petSpeedFactor = speedMultiplier * _speedVariation;

            switch (_currentState)
            {
                case PetState.Walking:
                    MoveHorizontally(_walkSpeed * petSpeedFactor * deltaTime, canvasWidth);
                    break;

                case PetState.Running:
                    MoveHorizontally(_runSpeed * petSpeedFactor * deltaTime, canvasWidth);
                    break;

                case PetState.Exiting:
                    // Walk at normal speed off screen
                    MoveHorizontally(_walkSpeed * petSpeedFactor * deltaTime, canvasWidth);

                    // Check if fully off screen
                    if (_hasExitedScreen)
                    {
                        HandleScreenExit(canvasWidth);
                    }
                    break;

                case PetState.Entering:
                    // Walk onto the screen
                    MoveHorizontally(_walkSpeed * petSpeedFactor * deltaTime, canvasWidth);
                    break;
            }

            if (Math.Abs(oldX - _x) > 0.001 || Math.Abs(oldY - _y) > 0.001)
            {
                PositionChanged?.Invoke(this, new PetPositionChangedEventArgs
                {
                    OldX = oldX,
                    OldY = oldY,
                    NewX = _x,
                    NewY = _y
                });
            }
        }

        private void HandleScreenExit(double canvasWidth)
        {
            _hasExitedScreen = false;
            var petSize = (int)Size;

            // Randomly decide whether to re-enter from the same side or opposite side
            var reenterFromOpposite = _random.NextDouble() < 0.5;

            if (reenterFromOpposite)
            {
                // Re-enter from the opposite side
                if (_direction == PetDirection.Right)
                {
                    // Exited right, enter from left
                    _x = -petSize;
                }
                else
                {
                    // Exited left, enter from right
                    _x = canvasWidth + petSize;
                }
            }
            else
            {
                // Re-enter from the same side (turn around)
                if (_direction == PetDirection.Right)
                {
                    // Exited right, re-enter from right walking left
                    _x = canvasWidth + petSize;
                    _direction = PetDirection.Left;
                }
                else
                {
                    // Exited left, re-enter from left walking right
                    _x = -petSize;
                    _direction = PetDirection.Right;
                }
            }

            // Switch to entering state
            SetState(PetState.Entering);
        }

        private void MoveHorizontally(double distance, double canvasWidth)
        {
            var direction = _direction == PetDirection.Right ? 1 : -1;
            _x += distance * direction;

            var petSize = (int)Size;

            // Check if pet has completely exited the screen
            if (_currentState == PetState.Exiting)
            {
                // Walking off right edge
                if (_direction == PetDirection.Right && _x > canvasWidth + petSize)
                {
                    _hasExitedScreen = true;
                }
                // Walking off left edge
                else if (_direction == PetDirection.Left && _x < -petSize * 2)
                {
                    _hasExitedScreen = true;
                }
            }
            else if (_currentState == PetState.Entering)
            {
                // Stop entering state once fully on screen
                var maxX = canvasWidth - petSize;
                if (_x >= petSize && _x <= maxX - petSize)
                {
                    // Fully on screen, transition to normal behavior
                    SetState(PetState.Walking);
                }
            }
            else
            {
                // Normal boundary behavior - start exiting when hitting edge
                var maxX = canvasWidth - petSize;
                if (_x <= 0 || _x >= maxX)
                {
                    // Use per-pet exit chance variation for unique behavior
                    if (_random.NextDouble() < _exitChanceVariation)
                    {
                        SetState(PetState.Exiting);
                    }
                    else
                    {
                        // Normal behavior - turn around
                        _x = Math.Max(0, Math.Min(_x, maxX));
                        ToggleDirection();
                    }
                }
            }
        }

        private double GetSpeedMultiplier()
        {
            return NaturalSpeedFactor(NaturalSpeed) * GlobalSpeedFactor();
        }

        private static double NaturalSpeedFactor(PetSpeed speed) => speed switch
        {
            PetSpeed.Lazy => 0.3,
            PetSpeed.Slow => 0.6,
            PetSpeed.Normal => 1.0,
            PetSpeed.Active => 1.4,
            PetSpeed.Hyper => 2.0,
            _ => 1.0
        };

        /// <summary>
        /// Returns a multiplier based on the global Pet Speed setting.
        /// Normal = 1.0 (no change), Lazy = 0.5 (half speed), Hyper = 2.0 (double speed).
        /// </summary>
        private static double GlobalSpeedFactor()
        {
            try
            {
                return General.Instance.PetSpeed switch
                {
                    PetSpeed.Lazy => 0.5,
                    PetSpeed.Slow => 0.75,
                    PetSpeed.Normal => 1.0,
                    PetSpeed.Active => 1.5,
                    PetSpeed.Hyper => 2.0,
                    _ => 1.0
                };
            }
            catch
            {
                return 1.0; // Default to normal speed if settings are unavailable
            }
        }

        private void TransitionToNextState()
        {
            // If returning from temporary state (like Happy)
            if (_returnToState.HasValue)
            {
                SetState(_returnToState.Value);
                _returnToState = null;
                return;
            }

            PetState nextState = ChooseNextState();
            SetState(nextState);
        }

        private PetState ChooseNextState()
        {
            // Normal state transitions
            var roll = _random.NextDouble();

            return _currentState switch
            {
                PetState.Idle => roll < 0.4 ? PetState.Walking :
                                 roll < 0.6 ? PetState.Running :
                                 roll < 0.7 ? PetState.Sleeping :
                                 PetState.Idle,

                PetState.Walking => roll < 0.3 ? PetState.Idle :
                                    roll < 0.5 ? ToggleDirection() :
                                    roll < 0.7 ? PetState.Running :
                                    PetState.Walking,

                PetState.Running => roll < 0.4 ? PetState.Walking :
                                    roll < 0.6 ? PetState.Idle :
                                    roll < 0.8 ? ToggleDirection() :
                                    PetState.Running,

                PetState.Sleeping => roll < 0.7 ? PetState.Idle : PetState.Sleeping,

                _ => PetState.Idle
            };
        }

        private PetState ToggleDirection()
        {
            PetDirection oldDirection = _direction;
            _direction = _direction == PetDirection.Left ? PetDirection.Right : PetDirection.Left;

            DirectionChanged?.Invoke(this, new PetDirectionChangedEventArgs
            {
                OldDirection = oldDirection,
                NewDirection = _direction
            });

            return _currentState; // Stay in same state
        }

        private static bool IsMotionState(PetState state)
        {
            return state is PetState.Walking or PetState.Running or PetState.Exiting or PetState.Entering or PetState.Chasing;
        }

        private static bool IsBlendState(PetState state)
        {
            return state is PetState.Idle or PetState.Walking or PetState.Running;
        }

        private static bool ShouldSmoothTransition(PetState oldState, PetState newState)
        {
            return oldState != newState && IsBlendState(oldState) && IsBlendState(newState);
        }

        public void SetState(PetState state)
        {
            PetState oldState = _currentState;
            var previousFrame = _currentFrame;
            var previousFrameCount = _frameCount;
            _currentState = state;
            _stateTimer = 0;
            _stateDuration = GetStateDuration(state);

            if (ShouldSmoothTransition(oldState, state))
            {
                _isStateTransitionActive = true;
                _stateTransitionTimer = 0;
                StateTransitionBlend = 0;
            }
            else
            {
                _isStateTransitionActive = false;
                _stateTransitionTimer = 0;
                StateTransitionBlend = 1.0;
            }

            // Initialize frame animation for this state
            ProceduralSpriteRenderer renderer = Animation.ProceduralSpriteRenderer.Instance;
            _currentFrame = 0;
            _frameTimer = 0;
            _frameCount = renderer.GetFrameCount(state);
            _frameDuration = renderer.GetFrameDuration(state);

            if (oldState != state && IsMotionState(oldState) && IsMotionState(state) && previousFrameCount > 1 && _frameCount > 1)
            {
                // Preserve normalized phase when transitioning between locomotion states
                // to avoid visible animation popping (frame 0 reset).
                var previousPhase = (double)previousFrame / previousFrameCount;
                _currentFrame = Math.Min(_frameCount - 1, (int)Math.Round(previousPhase * (_frameCount - 1)));
            }

            if (oldState != state)
            {
                StateChanged?.Invoke(this, new PetStateChangedEventArgs
                {
                    OldState = oldState,
                    NewState = state
                });

                // Show speech bubble for certain state transitions
                if (state == PetState.Sleeping)
                {
                    Speech?.Invoke(this, new PetSpeechEventArgs
                    {
                        Message = "💤",
                        DurationMs = 2000
                    });
                }
            }
        }

        private double GetStateDuration(PetState state)
        {
            // Apply per-pet variation to state durations for unique timing
            var baseDuration = state switch
            {
                PetState.Idle => RandomRange(_minIdleDuration, _maxIdleDuration),
                PetState.Walking => RandomRange(_minWalkDuration, _maxWalkDuration),
                PetState.Running => RandomRange(_minRunDuration, _maxRunDuration),
                PetState.Sleeping => RandomRange(5, 15),
                PetState.Happy => _happyDuration,
                PetState.Exiting => 30.0, // Long duration - will be cut short when off screen
                PetState.Entering => 30.0, // Long duration - will transition to Walking when on screen
                PetState.Dragging => double.MaxValue, // Indefinite - controlled by user
                _ => 3.0
            };

            // Apply per-pet time variation (except for special states)
            if (state != PetState.Exiting && state != PetState.Entering && state != PetState.Happy && state != PetState.Dragging && state != PetState.Chasing)
            {
                baseDuration *= _stateTimeVariation;
            }

            return baseDuration;
        }

        private double RandomRange(double min, double max)
        {
            return min + _random.NextDouble() * (max - min);
        }

        /// <summary>
        /// Forces the pet into a specific state, bypassing normal transition logic.
        /// Used for special behaviors like chasing a ball.
        /// </summary>
        public void ForceState(PetState state)
        {
            SetState(state);
        }

        /// <summary>
        /// Updates just the animation frame without full state update.
        /// Used when external code controls movement (like ball chasing).
        /// </summary>
        public void UpdateAnimation(double deltaTime)
        {
            UpdateFrameAnimation(deltaTime);
        }

        public void TriggerHappy()
        {
            if (_currentState == PetState.Happy)
            {
                return;
            }

            _returnToState = _currentState;
            SetState(PetState.Happy);
            // Note: No speech bubble on hover - only show bubbles for explicit actions
        }

        /// <summary>
        /// Starts dragging the pet - pauses normal movement and behavior.
        /// </summary>
        public void StartDrag()
        {
            if (_isDragging)
            {
                return;
            }

            _isDragging = true;
            SetState(PetState.Dragging);

            Speech?.Invoke(this, new PetSpeechEventArgs
            {
                Message = "😮",
                DurationMs = 1000
            });
        }

        /// <summary>
        /// Ends dragging and resumes normal behavior from idle state.
        /// </summary>
        public void EndDrag()
        {
            if (!_isDragging)
            {
                return;
            }

            _isDragging = false;

            // Resume with idle state (let it naturally transition from there)
            SetState(PetState.Idle);

            Speech?.Invoke(this, new PetSpeechEventArgs
            {
                Message = "😊",
                DurationMs = 1000
            });
        }

        /// <summary>
        /// Makes the pet react to a build completion.
        /// </summary>
        /// <param name="success">True if build succeeded, false if failed.</param>
        public void ReactToBuild(bool success)
        {
            if (success)
            {
                // Celebrate success!
                _returnToState = _currentState;
                SetState(PetState.Happy);

                var celebrations = new[] { "🎉", "✅", "🎊", "🥳", "👏" };
                var message = celebrations[_random.Next(celebrations.Length)];

                Speech?.Invoke(this, new PetSpeechEventArgs
                {
                    Message = message,
                    DurationMs = 2500
                });
            }
            else
            {
                // Sad about failure
                var sadMessages = new[] { "😢", "❌", "😿", "💔", "🙁" };
                var message = sadMessages[_random.Next(sadMessages.Length)];

                Speech?.Invoke(this, new PetSpeechEventArgs
                {
                    Message = message,
                    DurationMs = 2500
                });
            }
        }

        /// <summary>
        /// Shows a speech bubble with the specified message.
        /// </summary>
        public void ShowSpeech(string message, int durationMs = 2000)
        {
            Speech?.Invoke(this, new PetSpeechEventArgs
            {
                Message = message,
                DurationMs = durationMs
            });
        }

        public void SetPosition(double x, double y)
        {
            var oldX = _x;
            var oldY = _y;

            _x = x;
            _y = y;

            PositionChanged?.Invoke(this, new PetPositionChangedEventArgs
            {
                OldX = oldX,
                OldY = oldY,
                NewX = _x,
                NewY = _y
            });
        }

        public void SetDirection(PetDirection direction)
        {
            if (_direction != direction)
            {
                PetDirection oldDirection = _direction;
                _direction = direction;

                DirectionChanged?.Invoke(this, new PetDirectionChangedEventArgs
                {
                    OldDirection = oldDirection,
                    NewDirection = _direction
                });
            }
        }

        public virtual void Dispose()
        {
        }
    }
}
