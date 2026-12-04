using System;
using System.Collections.Generic;
using TopSpeed.Localization;
using TopSpeed.Menu;

namespace TopSpeed.Game
{
    internal sealed partial class Game
    {
        private ChoiceDialog? _controllerChoiceDialog;

        private void DismissControllerChoiceDialog()
        {
            if (_controllerChoiceDialog == null)
                return;

            _choices.Dismiss(_controllerChoiceDialog);
            _controllerChoiceDialog = null;
        }

        private void TryShowDeviceChoiceDialog()
        {
            // UpdateLogo replaces the menu stack with the main menu. A choice
            // opened before that transition would disappear but stay active.
            if (_state == AppState.Logo)
                return;
            if (_controllerChoiceDialog != null && !_input.TryGetPendingControllerChoices(out _))
                DismissControllerChoiceDialog();
            if (_input.TryGetAutomaticControllerSelection(out var automaticName))
                _speech.Speak(LocalizationService.Format(LocalizationService.Mark("Controller selected. {0}."), automaticName));
            if (!IsMenuState(_state))
                return;
            if (_textInputPromptActive || _inputMapping.IsActive || _shortcutMapping.IsActive)
                return;
            if (_choices.HasActiveChoiceDialog)
                return;
            if (_multiplayerCoordinator.Questions.HasActiveOverlayQuestion || _dialogs.HasActiveOverlayDialog)
                return;
            if (!_input.TryGetPendingControllerChoices(out var discovered) || discovered.Count == 0)
                return;

            var items = new Dictionary<int, string>();
            var guidByChoiceId = new Dictionary<int, Guid>();

            for (var i = 0; i < discovered.Count; i++)
            {
                var choiceId = i + 1;
                var choice = discovered[i];
                var label = choice.DisplayName;
                items[choiceId] = label;
                guidByChoiceId[choiceId] = choice.InstanceGuid;
            }

            _controllerChoiceDialog = new ChoiceDialog(
                LocalizationService.Mark("Choose controller"),
                LocalizationService.Mark("Multiple game controllers were detected. Select one controller to use."),
                items,
                onResult: result =>
                {
                    _controllerChoiceDialog = null;
                    if (result.IsCanceled)
                        return;

                    if (!guidByChoiceId.TryGetValue(result.ChoiceId, out var instanceGuid))
                        return;

                    if (_input.TrySelectController(instanceGuid))
                    {
                        if (items.TryGetValue(result.ChoiceId, out var label))
                            _speech.Speak(LocalizationService.Format(LocalizationService.Mark("Controller selected. {0}."), label));
                        else
                            _speech.Speak(LocalizationService.Mark("Controller selected."));
                        return;
                    }

                    _speech.Speak(LocalizationService.Mark("Unable to activate the selected controller."));
                });
            _choices.Show(_controllerChoiceDialog);
        }
    }
}

