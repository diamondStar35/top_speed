using System;
using System.Threading;
using System.Windows.Forms;
using TopSpeed.Runtime;

namespace TopSpeed.Windowing.WinForms
{
    internal sealed class WindowHost : IWindowHost, ITextInputService
    {
        private readonly GameWindow _window;
        private int _userClosePending;
        private bool _closeApproved;

        public event Action? Loaded;
        public event Action? Closed;

        public IntPtr NativeHandle => _window.Handle;

        public WindowHost()
        {
            _window = new GameWindow();
            _window.Load += OnLoaded;
            _window.FormClosing += OnClosing;
            _window.FormClosed += OnClosed;
        }

        public void Run()
        {
            Application.Run(_window);
        }

        public void RequestClose()
        {
            if (_window.IsDisposed)
                return;

            if (_window.InvokeRequired)
            {
                _window.BeginInvoke((Action)(() =>
                {
                    if (!_window.IsDisposed)
                        CloseApprovedWindow();
                }));
                return;
            }

            CloseApprovedWindow();
        }

        public bool ConsumeUserCloseRequest() => Interlocked.Exchange(ref _userClosePending, 0) != 0;

        private void CloseApprovedWindow()
        {
            _closeApproved = true;
            _window.Close();
        }

        private void OnClosing(object? sender, FormClosingEventArgs e)
        {
            if (_closeApproved || e.CloseReason != CloseReason.UserClosing)
                return;

            e.Cancel = true;
            Interlocked.Exchange(ref _userClosePending, 1);
        }

        public void ShowTextInput(string? initialText)
        {
            _window.ShowTextInput(initialText);
        }

        public void HideTextInput()
        {
            _window.HideTextInput();
        }

        public bool TryConsumeTextInput(out TextInputResult result)
        {
            return _window.TryConsumeTextInput(out result);
        }

        public void Dispose()
        {
            _window.Load -= OnLoaded;
            _window.FormClosing -= OnClosing;
            _window.FormClosed -= OnClosed;
            _window.Dispose();
        }

        private void OnLoaded(object? sender, EventArgs e)
        {
            Loaded?.Invoke();
        }

        private void OnClosed(object? sender, FormClosedEventArgs e)
        {
            Closed?.Invoke();
        }
    }
}


