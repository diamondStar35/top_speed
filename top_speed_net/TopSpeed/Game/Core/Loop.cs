using TopSpeed.Input;

namespace TopSpeed.Game
{
    internal sealed partial class Game
    {
        public void Update(float deltaSeconds)
        {
            _input.Update();
            UpdateDriveTouchControls(deltaSeconds);
            UpdateMultiplayerMenuTouchControls();

            TryShowDeviceChoiceDialog();

            var overlayDialogActive =
                _multiplayerCoordinator.Questions.HasActiveOverlayQuestion
                || _dialogs.HasActiveOverlayDialog
                || _choices.HasActiveChoiceDialog;
            // The full driving block is multiplayer-only, but the lighter menu-navigation trap applies
            // in every race mode so a menu that opens mid-race (e.g. the pit-stop choice dialog) always
            // keeps its navigation keys/buttons for itself. See DriveInput.IsInputTrappedByMenu.
            var inRace = IsRaceState(_state);
            var isDriving = inRace && _state != AppState.Paused;
            _driveInput.SetOverlayInputBlocked(_state == AppState.MultiplayerRace && overlayDialogActive);
            _driveInput.SetMenuNavigationActive(isDriving && overlayDialogActive);
            var trackpadMode = isDriving ? _settings.ControllerTrackpadMode : ControllerTrackpadMode.Off;
            _driveInput.Run(_input.CaptureDriveInputFrame(inRace && _settings.ControllerTiltSteering, trackpadMode), deltaSeconds);

            HandleGlobalVolumeShortcuts();
            UpdateTextInputPrompt();
            UpdateSessionReconnect();
            _stateMachine.Update(deltaSeconds);
            _multiplayerCommunicatorRuntime.Update(deltaSeconds);

            if (_pendingDriveStart)
            {
                _pendingDriveStart = false;
                StartDrive(_pendingMode);
            }
        }
    }
}


