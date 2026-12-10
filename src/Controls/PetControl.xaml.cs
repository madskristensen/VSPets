using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.VisualStudio.Imaging;
using VSPets.Animation;
using VSPets.Models;
using VSPets.Pets;
using VSPets.Services;

namespace VSPets.Controls
{
    /// <summary>
    /// WPF control that renders and animates a pet.
    /// </summary>
    public partial class PetControl : UserControl, IDisposable
    {
        private IPet _pet;
        private BasePet _basePet; // For accessing breathing/behavior
        private readonly DispatcherTimer _speechTimer;
        private readonly ScaleTransform _breathingTransform;
        private readonly ScaleTransform _transitionTransform;
        private readonly ScaleTransform _flipTransform;
        private readonly RotateTransform _idleTiltTransform;
        private readonly TranslateTransform _idleBobTransform;
        private readonly Effect _defaultSpeechBubbleEffect;
        private bool _isDisposed;

        // Drag state
        private bool _isDragging;
        private Point _dragStartPoint;
        private double _dragStartX;

        /// <summary>
        /// Gets or sets the pet this control displays.
        /// </summary>
        public IPet Pet
        {
            get => _pet;
            set
            {
                if (_pet != null)
                {
                    _pet.StateChanged -= OnPetStateChanged;
                    _pet.Speech -= OnPetSpeech;

                    if (_basePet != null)
                    {
                        _basePet.BehaviorTriggered -= OnPetBehavior;
                        _basePet.FrameChanged -= OnPetFrameChanged;
                    }
                }

                _pet = value;
                _basePet = value as BasePet;

                if (_pet != null)
                {
                    _pet.StateChanged += OnPetStateChanged;
                    _pet.Speech += OnPetSpeech;

                    if (_basePet != null)
                    {
                        _basePet.BehaviorTriggered += OnPetBehavior;
                        _basePet.FrameChanged += OnPetFrameChanged;
                    }

                    UpdateDisplay();
                    UpdateNameLabel();
                }
            }
        }

        public PetControl()
        {
            InitializeComponent();

            ThemedContextMenuHelper.ApplyVsTheme(ContextMenu);

            MenuAddPet.Icon = ThemedContextMenuHelper.CreateMenuIcon(KnownMonikers.AddItem);
            MenuRename.Icon = ThemedContextMenuHelper.CreateMenuIcon(KnownMonikers.Rename);
            MenuRemove.Icon = ThemedContextMenuHelper.CreateMenuIcon(KnownMonikers.Cancel);
            MenuSettings.Icon = ThemedContextMenuHelper.CreateMenuIcon(KnownMonikers.Settings);

            // Set up transforms - flip for direction, transition easing, and idle breathing
            _flipTransform = new ScaleTransform(1.0, 1.0);
            _transitionTransform = new ScaleTransform(1.0, 1.0);
            _breathingTransform = new ScaleTransform(1.0, 1.0);
            _idleTiltTransform = new RotateTransform(0);
            _idleBobTransform = new TranslateTransform(0, 0);

            ApplyStandardTransforms();
            PetSprite.RenderTransformOrigin = new Point(0.5, 0.5); // Scale from center for proper flipping

            // Set up event handlers
            MouseEnter += OnMouseEnter;
            MouseLeave += OnMouseLeave;
            MouseRightButtonUp += OnRightClick;
            MouseDoubleClick += OnDoubleClick;

            // Set up drag handlers
            MouseLeftButtonDown += OnMouseLeftButtonDown;
            MouseLeftButtonUp += OnMouseLeftButtonUp;
            MouseMove += OnMouseMove;

            // Initialize speech timer
            _speechTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(3000)
            };
            _speechTimer.Tick += (s, e) =>
            {
                HideSpeechBubble();
                _speechTimer.Stop();
            };

            _defaultSpeechBubbleEffect = SpeechBubble.Effect;
            // Note: Breathing animation is now driven by PetManager's central update timer
            // via the UpdateBreathing() method to reduce timer overhead
        }

        /// <summary>
        /// Updates the breathing animation. Called by PetManager during the central update tick.
        /// </summary>
        public void UpdateBreathing()
        {
            if (_basePet == null) return;

            // Apply breathing scale from the pet
            var scale = _basePet.BreathingScale;
            _breathingTransform.ScaleX = scale;
            _breathingTransform.ScaleY = scale;

            UpdateIdleMicroMotionTransforms();
            UpdateTransitionScale();
        }

        private void ApplyStandardTransforms()
        {
            var transformGroup = new TransformGroup();
            transformGroup.Children.Add(_flipTransform);
            transformGroup.Children.Add(_transitionTransform);
            transformGroup.Children.Add(_breathingTransform);
            transformGroup.Children.Add(_idleTiltTransform);
            transformGroup.Children.Add(_idleBobTransform);
            PetSprite.RenderTransform = transformGroup;
        }

        private void UpdateIdleMicroMotionTransforms()
        {
            if (_basePet == null)
            {
                _idleTiltTransform.Angle = 0;
                _idleBobTransform.Y = 0;
                return;
            }

            _idleTiltTransform.Angle = _basePet.IdleTiltDegrees;
            _idleBobTransform.Y = _basePet.IdleBobOffset;
        }

        private void UpdateTransitionScale()
        {
            if (_basePet == null)
            {
                _transitionTransform.ScaleX = 1.0;
                _transitionTransform.ScaleY = 1.0;
                return;
            }

            var blend = Math.Max(0.0, Math.Min(1.0, _basePet.StateTransitionBlend));
            var influence = (1.0 - blend) * Math.Max(0.2, _basePet.TransitionIntensity);
            if (influence <= 0)
            {
                _transitionTransform.ScaleX = 1.0;
                _transitionTransform.ScaleY = 1.0;
                return;
            }

            var state = _basePet.CurrentState;
            if (state == PetState.Running)
            {
                _transitionTransform.ScaleX = 1.0 + (0.06 * influence);
                _transitionTransform.ScaleY = 1.0 - (0.06 * influence);
            }
            else if (state == PetState.Idle)
            {
                _transitionTransform.ScaleX = 1.0 - (0.03 * influence);
                _transitionTransform.ScaleY = 1.0 + (0.03 * influence);
            }
            else
            {
                _transitionTransform.ScaleX = 1.0 + (0.02 * influence);
                _transitionTransform.ScaleY = 1.0 - (0.02 * influence);
            }
        }

        private void RunOnMainThread(Action action)
        {
            if (action == null)
            {
                return;
            }

            if (ThreadHelper.CheckAccess())
            {
                action();
                return;
            }

            ThreadHelper.JoinableTaskFactory.Run(async () =>
            {
                try
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    action();
                }
                catch (Exception ex)
                {
                    await ex.LogAsync();
                }
            });
        }

        private void OnPetFrameChanged(object sender, PetFrameChangedEventArgs e)
        {
            // Update display - central timer usually handles this, but sync if needed
            if (Dispatcher.CheckAccess())
            {
                UpdateDisplay();
            }
            else
            {
                RunOnMainThread(UpdateDisplay);
            }
        }

        private void OnPetBehavior(object sender, PetBehaviorEventArgs e)
        {
            if (PetManager.Instance.IsReducedPerformanceMode)
            {
                return;
            }

            // Show a visual indicator for certain behaviors
            switch (e.Behavior)
            {
                case "yawn":
                    // Could animate mouth opening or show emoji
                    break;
                case "stretch":
                    // Could animate a stretch pose
                    AnimateStretch(e.DurationMs);
                    break;
                case "look_around":
                    // Could animate eyes moving
                    AnimateLookAround(e.DurationMs);
                    break;
                case "ear_twitch":
                    // Subtle twitch animation
                    AnimateTwitch(e.DurationMs);
                    break;
                case "tail_wag":
                    // Could animate tail wagging
                    AnimateTailWag(e.DurationMs);
                    break;
            }
        }

        private void AnimateStretch(int durationMs)
        {
            // Create a stretch animation (scale wider, then back)
            var animation = new DoubleAnimation
            {
                From = 1.0,
                To = 1.15,
                Duration = TimeSpan.FromMilliseconds(durationMs / 2),
                AutoReverse = true,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
            };
            _breathingTransform.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        }

        private void AnimateLookAround(int durationMs)
        {
            // Create a slight horizontal shift animation
            var animation = new DoubleAnimation
            {
                From = 0,
                To = 3,
                Duration = TimeSpan.FromMilliseconds(durationMs / 4),
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(2),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
            };

            var translateTransform = new TranslateTransform();
            PetSprite.RenderTransform = new TransformGroup
            {
                Children = { _flipTransform, _transitionTransform, _breathingTransform, _idleTiltTransform, _idleBobTransform, translateTransform }
            };

            // Use animation Completed event instead of DispatcherTimer
            animation.Completed += (s, e) =>
            {
                // Restore the standard transform group
                ApplyStandardTransforms();
            };

            translateTransform.BeginAnimation(TranslateTransform.XProperty, animation);
        }

        private void AnimateTwitch(int durationMs)
        {
            // Quick scale twitch
            var animation = new DoubleAnimation
            {
                From = 1.0,
                To = 1.05,
                Duration = TimeSpan.FromMilliseconds(durationMs / 2),
                AutoReverse = true,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            _breathingTransform.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        }

        private void AnimateTailWag(int durationMs)
        {
            // Create a rotation wiggle animation
            var animation = new DoubleAnimation
            {
                From = -3,
                To = 3,
                Duration = TimeSpan.FromMilliseconds(100),
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(TimeSpan.FromMilliseconds(durationMs)),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
            };

            var rotateTransform = new RotateTransform();
            PetSprite.RenderTransform = new TransformGroup
            {
                Children = { _flipTransform, _transitionTransform, _breathingTransform, _idleTiltTransform, _idleBobTransform, rotateTransform }
            };

            // Use animation Completed event instead of DispatcherTimer
            animation.Completed += (s, e) =>
            {
                // Restore the standard transform group with flip, transition easing, and breathing
                ApplyStandardTransforms();
            };

            rotateTransform.BeginAnimation(RotateTransform.AngleProperty, animation);
        }

        /// <summary>
        /// Creates a PetControl for the specified pet.
        /// </summary>
        public static PetControl Create(IPet pet)
        {
            var control = new PetControl { Pet = pet };
            return control;
        }

        /// <summary>
        /// Updates the sprite size.
        /// </summary>
        public void SetSize(PetSize size)
        {
            var pixels = (int)size;
            PetSprite.Width = pixels;
            PetSprite.Height = pixels;
        }

        /// <summary>
        /// Sets the facing direction of the pet sprite.
        /// </summary>
        public void SetDirection(PetDirection direction)
        {
            var facesLeft = _basePet?.FacesLeftByDefault ?? true;
            // Flip based on the pet's artwork orientation
            _flipTransform.ScaleX = facesLeft
                ? (direction == PetDirection.Right ? -1 : 1)
                : (direction == PetDirection.Left ? -1 : 1);
        }

        /// <summary>
        /// Shows the speech bubble with a message.
        /// </summary>
        public void ShowSpeechBubble(string message, int durationMs = 3000)
        {
            var reducedEffects = PetManager.Instance.IsReducedPerformanceMode;

            SpeechText.Text = message;
            SpeechBubble.Visibility = Visibility.Visible;
            SpeechBubble.Effect = reducedEffects ? null : _defaultSpeechBubbleEffect;

            if (reducedEffects)
            {
                SpeechBubble.Opacity = 1;
            }
            else
            {
                var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200));
                SpeechBubble.BeginAnimation(OpacityProperty, fadeIn);
            }

            // Set up timer to hide
            _speechTimer.Stop();
            _speechTimer.Interval = TimeSpan.FromMilliseconds(durationMs);
            _speechTimer.Start();
        }

        /// <summary>
        /// Hides the speech bubble.
        /// </summary>
        public void HideSpeechBubble()
        {
            if (PetManager.Instance.IsReducedPerformanceMode)
            {
                SpeechBubble.BeginAnimation(OpacityProperty, null);
                SpeechBubble.Opacity = 0;
                SpeechBubble.Visibility = Visibility.Collapsed;
                return;
            }

            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200));
            fadeOut.Completed += (s, e) => SpeechBubble.Visibility = Visibility.Collapsed;
            SpeechBubble.BeginAnimation(OpacityProperty, fadeOut);
        }

        private void UpdateDisplay()
        {
            if (_pet == null) return;

            // Update sprite based on current state and frame
            UpdateSprite();

            // Update direction
            SetDirection(_pet.Direction);

            // Update size
            SetSize(_pet.Size);
            UpdateTransitionScale();
        }

        private void UpdateSprite()
        {
            if (_pet == null) return;

            // Use the procedural sprite renderer with the current animation frame
            var frame = _basePet?.CurrentFrame ?? 0;
            BitmapSource sprite = ProceduralSpriteRenderer.Instance.RenderFrame(
                _pet.PetType,
                _pet.Color,
                _pet.CurrentState,
                frame,
                (int)_pet.Size);

            if (sprite != null)
            {
                PetSprite.Source = sprite;
            }
        }

        private void UpdateNameLabel()
        {
            if (_pet != null)
            {
                NameText.Text = $"{_pet.Name} {_pet.Emoji}";
                // ToolTip removed - using NameLabel instead to avoid duplication
            }
        }

        private void OnPetStateChanged(object sender, PetStateChangedEventArgs e)
        {
            if (Dispatcher.CheckAccess())
            {
                UpdateSprite();
            }
            else
            {
                RunOnMainThread(UpdateSprite);
            }
        }

        private void OnPetSpeech(object sender, PetSpeechEventArgs e)
        {
            if (Dispatcher.CheckAccess())
            {
                ShowSpeechBubble(e.Message, e.DurationMs);
            }
            else
            {
                RunOnMainThread(() => ShowSpeechBubble(e.Message, e.DurationMs));
            }
        }

        private void OnMouseEnter(object sender, MouseEventArgs e)
        {
            // Show name label
            NameLabel.Visibility = Visibility.Visible;

            // Update sprite immediately to show happy expression
            UpdateSprite();

            // Trigger happy animation on the pet model
            _pet?.TriggerHappy();
        }

        private void OnMouseLeave(object sender, MouseEventArgs e)
        {
            // Hide name label
            NameLabel.Visibility = Visibility.Collapsed;

            // Update sprite to return to normal expression
            UpdateSprite();

            // End drag if mouse leaves while dragging
            if (_isDragging)
            {
                EndDrag();
            }
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_pet == null) return;

            // Start drag operation
            _isDragging = true;
            _dragStartPoint = e.GetPosition(Parent as UIElement);
            _dragStartX = _pet.X;

            // Capture mouse to receive events even if cursor leaves control
            CaptureMouse();

            // Notify pet that dragging started
            _pet.StartDrag();

            e.Handled = true;
        }

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDragging)
            {
                EndDrag();
                e.Handled = true;
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging || _pet == null) return;

            // Calculate new position based on drag delta
            Point currentPoint = e.GetPosition(Parent as UIElement);
            var deltaX = currentPoint.X - _dragStartPoint.X;
            var newX = _dragStartX + deltaX;

            // Clamp to canvas bounds
            if (Parent is Canvas canvas)
            {
                var maxX = canvas.ActualWidth - ActualWidth;
                newX = Math.Max(0, Math.Min(newX, maxX));
            }

            // Update pet position
            _pet.SetPosition(newX, _pet.Y);

            // Update control position immediately
            Canvas.SetLeft(this, newX);
        }

        private void EndDrag()
        {
            if (!_isDragging) return;

            _isDragging = false;
            ReleaseMouseCapture();

            // Notify pet that dragging ended
            _pet?.EndDrag();
        }

        private void OnRightClick(object sender, MouseButtonEventArgs e)
        {
            // Context menu will show automatically
            // Show a greeting while menu is open
            ShowSpeechBubble(_pet?.HelloMessage ?? "Hello!", 2000);
        }

        private void OnDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (_pet == null) return;

            // Throw a ball!
            var petX = Canvas.GetLeft(this);
            var petCenterX = petX + ActualWidth / 2;

            // Fire and forget - the ball throwing is handled asynchronously
            _ = Services.PetManager.Instance.ThrowBallAsync(petCenterX, _pet.Id);

            // Show excited reaction
            ShowSpeechBubble("⚾", 1000);
        }

        private void OnRenameClick(object sender, RoutedEventArgs e)
        {
            if (_pet == null) return;

            // Create a simple input dialog
            var dialog = new Window
            {
                Title = "Rename Pet",
                Width = 300,
                Height = 150,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };

            var stackPanel = new StackPanel { Margin = new Thickness(12) };
            var label = new TextBlock
            {
                Text = $"Enter a new name for {_pet.Name}:",
                Margin = new Thickness(0, 0, 0, 8)
            };
            var textBox = new TextBox
            {
                Text = _pet.Name,
                Margin = new Thickness(0, 0, 0, 10)
            };
            textBox.SelectAll();

            var buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 4, 0, 0)
            };
            var okButton = new Button
            {
                Content = "OK",
                Width = 75,
                Margin = new Thickness(0, 0, 8, 0),
                IsDefault = true
            };
            var cancelButton = new Button
            {
                Content = "Cancel",
                Width = 75,
                IsCancel = true
            };

            okButton.Click += (s, args) =>
            {
                if (!string.IsNullOrWhiteSpace(textBox.Text))
                {
                    _pet.Name = textBox.Text.Trim();
                    UpdateNameLabel();
                    ShowSpeechBubble($"Call me {_pet.Name}! 😊", 2000);
                }
                dialog.DialogResult = true;
                dialog.Close();
            };

            cancelButton.Click += (s, args) => dialog.Close();

            buttonPanel.Children.Add(okButton);
            buttonPanel.Children.Add(cancelButton);
            stackPanel.Children.Add(label);
            stackPanel.Children.Add(textBox);
            stackPanel.Children.Add(buttonPanel);
            dialog.Content = stackPanel;

            textBox.Focus();
            dialog.ShowDialog();
        }

        private void OnRemoveClick(object sender, RoutedEventArgs e)
        {
            ThreadHelper.JoinableTaskFactory.Run(RemovePetFromMenuAsync);
        }

        private async Task RemovePetFromMenuAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

            if (_pet == null)
            {
                return;
            }

            // Show goodbye message
            ShowSpeechBubble("Bye bye! 👋", 1000);

            // Wait a moment for the message to show
            await Task.Delay(500);

            // Remove the pet via PetManager
            await Services.PetManager.Instance.RemovePetAsync(_pet.Id);
        }

        private void OnAddPetClick(object sender, RoutedEventArgs e)
        {
            ThreadHelper.JoinableTaskFactory.Run(AddPetFromMenuAsync);
        }

        private async Task AddPetFromMenuAsync()
        {
            try
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

                var dialog = new PetSelectionDialog();

                if (dialog.ShowModal() == true)
                {
                    await Services.PetManager.Instance.AddPetAsync(dialog.SelectedPetType, dialog.SelectedColor);
                }
            }
            catch (Exception ex)
            {
                await ex.LogAsync();
            }
        }

        private void OnSettingsClick(object sender, RoutedEventArgs e)
        {
            // Open the VS Pets options page in Tools > Options
            VS.Settings.OpenAsync<Options.OptionsProvider.GeneralOptions>().FireAndForget();
        }

        /// <summary>
        /// Disposes the control and cleans up event subscriptions.
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;

            // End any active drag
            if (_isDragging)
            {
                EndDrag();
            }

            // Stop and clean up timers
            _speechTimer?.Stop();

            // Unsubscribe from mouse events
            MouseEnter -= OnMouseEnter;
            MouseLeave -= OnMouseLeave;
            MouseRightButtonUp -= OnRightClick;
            MouseLeftButtonDown -= OnMouseLeftButtonDown;
            MouseLeftButtonUp -= OnMouseLeftButtonUp;
            MouseMove -= OnMouseMove;

            // Unsubscribe from pet events
            if (_pet != null)
            {
                _pet.StateChanged -= OnPetStateChanged;
                _pet.Speech -= OnPetSpeech;
            }

            if (_basePet != null)
            {
                _basePet.BehaviorTriggered -= OnPetBehavior;
                _basePet.FrameChanged -= OnPetFrameChanged;
            }

            _pet = null;
            _basePet = null;
        }
    }
}
