using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;
using TopSpeed.Localization;

namespace TopSpeed.Server.Service
{
    /// <summary>
    /// Drives the Windows service manager through its own API rather than by running sc.exe.
    ///
    /// Not for secrecy, since nothing here is secret, but because sc.exe is driven entirely by
    /// the shape of its command line: the space after "binPath=" is load bearing, quoting a
    /// path that contains spaces inside an argument that is itself quoted is a well known trap,
    /// and a mistake shows up as a service that registers happily and then fails to start. The
    /// API takes the path as a value, so none of that can happen, and it reports why it failed.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class WindowsServiceManager : IServiceManager
    {
        private const string RunAsAccount = @"NT AUTHORITY\LocalService";

        public ServiceStatus Query(string directory)
        {
            var name = ServiceIdentity.NameFor(directory);
            try
            {
                using var controller = new ServiceController(name);
                var state = controller.Status switch
                {
                    ServiceControllerStatus.Running => ServiceInstallState.Running,
                    ServiceControllerStatus.StartPending => ServiceInstallState.Running,
                    ServiceControllerStatus.Stopped => ServiceInstallState.Stopped,
                    ServiceControllerStatus.StopPending => ServiceInstallState.Stopped,
                    _ => ServiceInstallState.Unknown
                };

                return new ServiceStatus(state, name, controller.StartType == ServiceStartMode.Automatic);
            }
            catch (InvalidOperationException)
            {
                // The only way the manager reports "no such service" is by throwing.
                return new ServiceStatus(ServiceInstallState.NotInstalled, name, false);
            }
            catch (Win32Exception)
            {
                return new ServiceStatus(ServiceInstallState.NotInstalled, name, false);
            }
        }

        public ServiceActionResult Install(string directory, bool startAutomatically)
        {
            if (ServiceIdentity.IsProtectedLocation(directory, out var location))
            {
                return ServiceActionResult.Failed(LocalizationService.Format(
                    LocalizationService.Mark("This server cannot be installed as a service from {0}. The server updates itself in place, so it must run from a folder it can write to, and giving a service write access inside a protected location would let anything that can write there run as that service later. Move the server folder somewhere else, such as a folder you created yourself, and install it from there."),
                    location ?? string.Empty));
            }

            var executable = ServiceIdentity.ExecutablePathFor(directory);
            if (!File.Exists(executable))
            {
                return ServiceActionResult.Failed(LocalizationService.Format(
                    LocalizationService.Mark("The server program was not found at {0}."),
                    executable));
            }

            // Asked before the rights are, for the same reason removal asks: a folder that
            // already has a service can be told so without a consent prompt, and the answer does
            // not change for having been elevated. Without this the only copy that can find out
            // is the elevated one, whose window is hidden, so the reason went where nobody could
            // read it and all that came back was that it had not worked.
            if (Query(directory).IsInstalled)
            {
                return Failure(ERROR_SERVICE_EXISTS);
            }

            if (!IsElevated())
                return ServiceActionResult.RequiresElevation();

            var name = ServiceIdentity.NameFor(directory);
            var manager = IntPtr.Zero;
            var service = IntPtr.Zero;
            try
            {
                manager = OpenSCManagerW(null, null, SC_MANAGER_CONNECT | SC_MANAGER_CREATE_SERVICE);
                if (manager == IntPtr.Zero)
                    return Failure(Marshal.GetLastWin32Error());

                service = CreateServiceW(
                    manager,
                    name,
                    ServiceIdentity.DisplayNameFor(directory),
                    SERVICE_ALL_ACCESS,
                    SERVICE_WIN32_OWN_PROCESS,
                    startAutomatically ? SERVICE_AUTO_START : SERVICE_DEMAND_START,
                    SERVICE_ERROR_NORMAL,
                    ServiceIdentity.CommandLineFor(directory),
                    null,
                    IntPtr.Zero,
                    null,
                    // No password, and none is possible: this account has none to steal, and
                    // nothing has to be stored anywhere for the service to start again.
                    RunAsAccount,
                    null);

                if (service == IntPtr.Zero)
                {
                    return Failure(Marshal.GetLastWin32Error());
                }

                SetDescription(service, ServiceIdentity.DescriptionFor(directory));
                SetRestartOnFailure(service);

                var granted = GrantServiceAccountAccess(directory);
                if (granted != null)
                    return granted;

                var installed = LocalizationService.Format(
                    LocalizationService.Mark("Installed as service \"{0}\", running as {1}."),
                    name,
                    RunAsAccount);

                if (!AllowStartingAndStopping(service))
                {
                    installed += "\n" + LocalizationService.Translate(LocalizationService.Mark(
                        "Starting and stopping it will need administrator rights, because this account could not grant them here."));
                }

                // Nothing is said here about a server already running from this folder.
                // Installing registers the service to start with the machine and starts nothing
                // now, so a server running at this moment is neither in the way nor relevant,
                // and starting the service later stops it as part of doing so.
                return ServiceActionResult.Ok(installed);
            }
            finally
            {
                if (service != IntPtr.Zero)
                    CloseServiceHandle(service);
                if (manager != IntPtr.Zero)
                    CloseServiceHandle(manager);
            }
        }

        public ServiceActionResult Uninstall(string directory)
        {
            var name = ServiceIdentity.NameFor(directory);

            // Asked before the rights are, so that being told nothing is installed does not
            // cost a consent prompt. Querying needs no privilege; removing does.
            var status = Query(directory);
            if (status.State == ServiceInstallState.NotInstalled)
            {
                return Failure(ERROR_SERVICE_DOES_NOT_EXIST);
            }

            if (!IsElevated())
                return ServiceActionResult.RequiresElevation();

            // Removing a running service leaves it registered until the last handle closes and
            // the machine reboots, so it is stopped first and the caller is spared a service
            // that is neither present nor gone.
            if (status.State == ServiceInstallState.Running)
            {
                var stopped = Stop(directory);
                if (!stopped.Succeeded)
                    return stopped;
            }

            var manager = IntPtr.Zero;
            var service = IntPtr.Zero;
            try
            {
                manager = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
                if (manager == IntPtr.Zero)
                    return Failure(Marshal.GetLastWin32Error());

                service = OpenServiceW(manager, name, DELETE);
                if (service == IntPtr.Zero)
                {
                    return Failure(Marshal.GetLastWin32Error());
                }

                if (!DeleteService(service))
                    return Failure(Marshal.GetLastWin32Error());
            }
            finally
            {
                if (service != IntPtr.Zero)
                    CloseServiceHandle(service);
                if (manager != IntPtr.Zero)
                    CloseServiceHandle(manager);
            }

            // Windows accepts the removal at once but only carries it out when nothing has the
            // service open any more, and the Services window does for as long as it is showing.
            // So this looks again, now that the handles above are closed.
            if (!IsGoneSoon(directory))
                return Failure(ERROR_SERVICE_MARKED_FOR_DELETE);

            return ServiceActionResult.Ok(LocalizationService.Format(
                LocalizationService.Mark("Removed service \"{0}\"."),
                name));
        }

        private bool IsGoneSoon(string directory)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                if (!Query(directory).IsInstalled)
                    return true;

                Thread.Sleep(200);
            }

            return !Query(directory).IsInstalled;
        }

        public ServiceActionResult Start(string directory)
        {
            var name = ServiceIdentity.NameFor(directory);
            try
            {
                using var controller = new ServiceController(name);
                if (controller.Status == ServiceControllerStatus.Running)
                {
                    return ServiceActionResult.Ok(LocalizationService.Translate(LocalizationService.Mark(
                        "The service is already running.")));
                }

                // A service still on its way down will not accept a start, and the manager
                // reports that in a way indistinguishable from there being no such service.
                // Waiting for it to land is both the accurate answer and the one anybody
                // watching would give.
                if (controller.Status == ServiceControllerStatus.StopPending)
                    controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(40));

                // Checked here rather than left to fail. Only one server may run from a folder,
                // and the service enforces that by finding the endpoint taken and exiting at
                // once. The manager can only report that as a start that did not complete,
                // which says nothing about the reason, and the reason is nearly always that the
                // person installing it is sitting in front of the very server in the way.
                if (Control.ControlTransport.EndpointExists(directory))
                {
                    return Failure(FailedFolderInUse);
                }

                if (controller.Status != ServiceControllerStatus.StartPending)
                    controller.Start();
                controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                return ServiceActionResult.Ok(LocalizationService.Translate(LocalizationService.Mark(
                    "The service is running.")));
            }
            catch (InvalidOperationException ex) when (IsAccessDenied(ex))
            {
                return ServiceActionResult.RequiresElevation();
            }
            catch (InvalidOperationException ex)
            {
                return Failure(ex);
            }
            catch (System.ServiceProcess.TimeoutException)
            {
                return Failure(FailedToFinishStarting);
            }
        }

        /// <summary>
        /// Windows has no restart of its own, so this is the two halves in order, which is also
        /// what the Restart button in services.msc does. Both are reported: a stop that failed
        /// must not read as a restart that worked.
        /// </summary>
        public ServiceActionResult Restart(string directory)
        {
            var stopped = Stop(directory);
            if (!stopped.Succeeded)
                return stopped;

            var started = Start(directory);
            return started.Succeeded
                ? ServiceActionResult.Ok(stopped.Message + "\n" + started.Message)
                : started;
        }

        public ServiceActionResult Stop(string directory)
        {
            var name = ServiceIdentity.NameFor(directory);
            try
            {
                using var controller = new ServiceController(name);
                if (controller.Status == ServiceControllerStatus.Stopped)
                {
                    return ServiceActionResult.Ok(LocalizationService.Translate(LocalizationService.Mark(
                        "The service is already stopped.")));
                }

                // One already on its way down refuses to be told again, and only needs waiting for.
                if (controller.Status != ServiceControllerStatus.StopPending)
                    controller.Stop();
                controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(40));
                return ServiceActionResult.Ok(LocalizationService.Translate(LocalizationService.Mark(
                    "The service is stopped.")));
            }
            catch (InvalidOperationException ex) when (IsAccessDenied(ex))
            {
                return ServiceActionResult.RequiresElevation();
            }
            catch (InvalidOperationException ex)
            {
                return Failure(ex);
            }
            catch (System.ServiceProcess.TimeoutException)
            {
                return Failure(FailedToStopInTime);
            }
        }

        /// <summary>
        /// Lets the account the service runs as write to the server folder.
        ///
        /// The server keeps its settings, its log and its own updates here, and LocalService is
        /// not granted anything in an ordinary folder by default. Without this the service
        /// starts and then fails at the first thing it tries to save.
        /// </summary>
        private static ServiceActionResult? GrantServiceAccountAccess(string directory)
        {
            try
            {
                var info = new DirectoryInfo(ControlEndpointDirectory(directory));
                var security = info.GetAccessControl();
                security.AddAccessRule(new FileSystemAccessRule(
                    new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null),
                    FileSystemRights.Modify,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow));
                info.SetAccessControl(security);
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return Failure(FailedToGrantFolderAccess);
            }
            catch (IOException ex)
            {
                return ServiceActionResult.Failed(ex.Message);
            }
        }

        private static string ControlEndpointDirectory(string directory)
        {
            return ServiceIdentity.DisplayPath(directory);
        }

        /// <summary>
        /// Lets whoever is logged on start and stop this service without becoming an
        /// administrator first.
        ///
        /// Windows grants ordinary accounts only the right to look at a service; starting and
        /// stopping one belongs to administrators. That is a sensible default for services
        /// somebody else installed, and a poor fit for a portable game server whose owner is
        /// the person sitting at the machine. Done here because this is the moment the rights
        /// to change it exist, and the alternative is a consent prompt every time.
        ///
        /// Stopping is given away with a clear conscience: any interactive account can already
        /// attach to this server and type shutdown, so this only makes the service manager
        /// agree with what the control channel has allowed all along. Starting is no more than
        /// running what was already registered, under the account it was registered with.
        ///
        /// What is deliberately not granted is the right to change the registration. That one
        /// is not divided by field: it would also rewrite which program runs and which account
        /// runs it, needing no password to name a more privileged one, and it is the reason the
        /// service is not allowed to rewrite its own label either.
        ///
        /// The account the service itself runs under is given starting, and only starting. That
        /// is what lets an update finish in seconds: the updater, which is left behind by the
        /// stopping server and inherits its account, puts the service back the moment the files
        /// are in place, instead of the service manager doing it two minutes later on the
        /// assumption that something crashed. Stopping is not included, because the server stops
        /// itself and nothing on that side ever needs to ask.
        /// </summary>
        private static bool AllowStartingAndStopping(IntPtr service)
        {
            try
            {
                if (!QueryServiceObjectSecurity(service, SecurityInfos.DiscretionaryAcl, Array.Empty<byte>(), 0, out var needed)
                    && Marshal.GetLastWin32Error() != ERROR_INSUFFICIENT_BUFFER)
                {
                    return false;
                }

                var current = new byte[needed];
                if (!QueryServiceObjectSecurity(service, SecurityInfos.DiscretionaryAcl, current, needed, out _))
                    return false;

                var descriptor = new RawSecurityDescriptor(current, 0);
                var acl = descriptor.DiscretionaryAcl;
                if (acl == null)
                    return false;

                // Appended rather than inserted at the front, so that any rule already refusing
                // somebody is still considered first and this cannot quietly overrule it.
                acl.InsertAce(acl.Count, new CommonAce(
                    AceFlags.None,
                    AceQualifier.AccessAllowed,
                    StartStopRights,
                    new SecurityIdentifier(WellKnownSidType.InteractiveSid, null),
                    isCallback: false,
                    opaque: null));

                acl.InsertAce(acl.Count, new CommonAce(
                    AceFlags.None,
                    AceQualifier.AccessAllowed,
                    SelfStartRights,
                    new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null),
                    isCallback: false,
                    opaque: null));
                descriptor.DiscretionaryAcl = acl;

                var updated = new byte[descriptor.BinaryLength];
                descriptor.GetBinaryForm(updated, 0);
                return SetServiceObjectSecurity(service, SecurityInfos.DiscretionaryAcl, updated);
            }
            catch (Exception)
            {
                // Worth reporting but never worth failing an install over: the service works,
                // it just asks for rights when it is started or stopped.
                return false;
            }
        }

        private static void SetDescription(IntPtr service, string description)
        {
            var text = Marshal.StringToHGlobalUni(description);
            try
            {
                var info = new SERVICE_DESCRIPTION { lpDescription = text };
                ChangeServiceConfig2W(service, SERVICE_CONFIG_DESCRIPTION, ref info);
            }
            finally
            {
                Marshal.FreeHGlobal(text);
            }
        }

        /// <summary>
        /// Has the manager start the server again if it exits unexpectedly. This is also what
        /// lets the server update itself later: it can stop, knowing something will bring it
        /// back, without needing the privilege to start a service.
        /// </summary>
        private static void SetRestartOnFailure(IntPtr service)
        {
            const int actionCount = 3;
            var actions = Marshal.AllocHGlobal(Marshal.SizeOf<SC_ACTION>() * actionCount);
            try
            {
                for (var i = 0; i < actionCount; i++)
                {
                    Marshal.StructureToPtr(
                        new SC_ACTION { Type = SC_ACTION_RESTART, Delay = RestartDelayMilliseconds },
                        actions + (Marshal.SizeOf<SC_ACTION>() * i),
                        false);
                }

                var failure = new SERVICE_FAILURE_ACTIONS
                {
                    dwResetPeriod = 86400,
                    lpRebootMsg = IntPtr.Zero,
                    lpCommand = IntPtr.Zero,
                    cActions = actionCount,
                    lpsaActions = actions
                };

                ChangeServiceConfig2W(service, SERVICE_CONFIG_FAILURE_ACTIONS, ref failure);
            }
            finally
            {
                Marshal.FreeHGlobal(actions);
            }

            // Without this, the actions above only ever apply to a service that crashed, and a
            // server that stopped tidily to apply an update would stay stopped no matter what
            // exit code it reported. This is the "enable actions for stops with errors" box in
            // the services window, and it is what makes an update able to bring itself back.
            var flag = new SERVICE_FAILURE_ACTIONS_FLAG { fFailureActionsOnNonCrashFailures = true };
            ChangeServiceConfig2W(service, SERVICE_CONFIG_FAILURE_ACTIONS_FLAG, ref flag);
        }

        public static bool IsElevated()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static bool IsAccessDenied(Exception ex)
        {
            return ex.InnerException is Win32Exception win32 && win32.NativeErrorCode == ERROR_ACCESS_DENIED;
        }

        /// <summary>
        /// A failure known by its number, which is Windows' own where it has one. The number is
        /// also what the process ends with, so that a copy started for its rights, whose window
        /// is hidden, can still have its reason told by the copy somebody is looking at.
        /// </summary>
        private static ServiceActionResult Failure(int code)
        {
            return ServiceActionResult.Failed(MessageFor(code), Math.Max(code, 1));
        }

        /// <summary>
        /// The manager wraps every refusal in the same exception. Which one it was is inside.
        /// </summary>
        internal static ServiceActionResult Failure(InvalidOperationException ex)
        {
            return ex.InnerException is Win32Exception win32
                ? Failure(win32.NativeErrorCode)
                : ServiceActionResult.Failed(ex.Message);
        }

        /// <summary>
        /// Why a copy of this program that did one thing and ended with this did not do it, or
        /// null when the code does not say: one is every failure with no number of its own, and
        /// a negative one is a process that crashed or was ended.
        /// </summary>
        internal static string? ExplainExitCode(int code)
        {
            return code > 1 ? MessageFor(code) : null;
        }

        private static string MessageFor(int code)
        {
            return code switch
            {
                ERROR_SERVICE_EXISTS => LocalizationService.Translate(LocalizationService.Mark(
                    "A service is already installed for this folder.")),
                ERROR_SERVICE_DOES_NOT_EXIST => LocalizationService.Translate(LocalizationService.Mark(
                    "No service is installed for this folder.")),
                ERROR_SERVICE_MARKED_FOR_DELETE => LocalizationService.Translate(LocalizationService.Mark(
                    "A service for this folder is still being removed. Close the Services window if it is open, then try again.")),
                FailedFolderInUse => LocalizationService.Translate(LocalizationService.Mark(
                    "A server is already running from this folder, so the service cannot start as well. Stop that server first, and then start the service.")),
                FailedToFinishStarting => LocalizationService.Translate(LocalizationService.Mark(
                    "The service did not finish starting. Check the server log in its folder.")),
                FailedToStopInTime => LocalizationService.Translate(LocalizationService.Mark(
                    "The service did not stop in time.")),
                FailedToGrantFolderAccess => LocalizationService.Translate(LocalizationService.Mark(
                    "The service was installed, but this account could not give it write access to the server folder. The service will not be able to save settings or updates until that is granted.")),
                _ => new Win32Exception(code).Message
            };
        }

        private const int SC_MANAGER_CONNECT = 0x0001;
        private const int SC_MANAGER_CREATE_SERVICE = 0x0002;
        private const int SERVICE_ALL_ACCESS = 0xF01FF;
        private const int DELETE = 0x00010000;
        private const int SERVICE_WIN32_OWN_PROCESS = 0x00000010;
        private const int SERVICE_AUTO_START = 0x00000002;
        private const int SERVICE_DEMAND_START = 0x00000003;
        private const int SERVICE_ERROR_NORMAL = 0x00000001;
        private const int SERVICE_CONFIG_DESCRIPTION = 1;
        private const int SERVICE_CONFIG_FAILURE_ACTIONS = 2;
        private const int SERVICE_CONFIG_FAILURE_ACTIONS_FLAG = 4;

        /// <summary>
        /// How long the manager waits before starting a server that stopped without being asked
        /// to. This is the safety net, not the way an update comes back: the updater puts the
        /// service back itself as soon as the files are in place, so by the time this elapses
        /// there is normally a server running and starting one again does nothing.
        ///
        /// It stays long because of what it catches. An updater that was killed, or one too old
        /// to know how to start a service, leaves the folder rewritten and nothing running, and
        /// this is what notices. Starting too early is the worse mistake in that situation: the
        /// new server locks its own files, the updater's remaining writes fail, and the folder
        /// ends up holding two versions rather than failing cleanly. A realistic unpack is
        /// seconds, so two minutes is roughly ten times over.
        /// </summary>
        private const int RestartDelayMilliseconds = 120000;
        private const int SC_ACTION_RESTART = 1;
        private const int ERROR_ACCESS_DENIED = 5;
        private const int ERROR_INSUFFICIENT_BUFFER = 122;

        /// <summary>
        /// Start, stop, and enough to see which of the two it currently is. Notably absent is
        /// anything that changes the registration.
        /// </summary>
        private const int StartStopRights = SERVICE_QUERY_STATUS | SERVICE_START | SERVICE_STOP | READ_CONTROL;

        /// <summary>
        /// What the service's own account gets: enough to put itself back after an update, and
        /// no more. Stopping is left out because the server stops itself and never has to ask,
        /// and an account that cannot stop the service cannot use this to interrupt one.
        /// </summary>
        private const int SelfStartRights = SERVICE_QUERY_STATUS | SERVICE_START | READ_CONTROL;

        private const int SERVICE_QUERY_STATUS = 0x0004;
        private const int SERVICE_START = 0x0010;
        private const int SERVICE_STOP = 0x0020;
        private const int READ_CONTROL = 0x00020000;
        private const int ERROR_SERVICE_DOES_NOT_EXIST = 1060;
        private const int ERROR_SERVICE_MARKED_FOR_DELETE = 1072;
        private const int ERROR_SERVICE_EXISTS = 1073;

        // Failures Windows has no number for. The bit is the one it leaves to applications, so
        // none of these can be taken for one of its own.
        private const int FailedFolderInUse = 0x20000001;
        private const int FailedToFinishStarting = 0x20000002;
        private const int FailedToStopInTime = 0x20000003;
        private const int FailedToGrantFolderAccess = 0x20000004;

        [StructLayout(LayoutKind.Sequential)]
        private struct SERVICE_DESCRIPTION
        {
            public IntPtr lpDescription;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SERVICE_FAILURE_ACTIONS_FLAG
        {
            [MarshalAs(UnmanagedType.Bool)]
            public bool fFailureActionsOnNonCrashFailures;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SC_ACTION
        {
            public int Type;
            public int Delay;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SERVICE_FAILURE_ACTIONS
        {
            public int dwResetPeriod;
            public IntPtr lpRebootMsg;
            public IntPtr lpCommand;
            public int cActions;
            public IntPtr lpsaActions;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, int access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenServiceW(IntPtr manager, string serviceName, int access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateServiceW(
            IntPtr manager,
            string serviceName,
            string displayName,
            int desiredAccess,
            int serviceType,
            int startType,
            int errorControl,
            string binaryPath,
            string? loadOrderGroup,
            IntPtr tagId,
            string? dependencies,
            string? accountName,
            string? password);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteService(IntPtr service);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryServiceObjectSecurity(
            IntPtr service,
            SecurityInfos securityInformation,
            byte[] descriptor,
            uint bufferSize,
            out uint bytesNeeded);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetServiceObjectSecurity(
            IntPtr service,
            SecurityInfos securityInformation,
            byte[] descriptor);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseServiceHandle(IntPtr handle);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChangeServiceConfig2W(IntPtr service, int infoLevel, ref SERVICE_DESCRIPTION info);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChangeServiceConfig2W(IntPtr service, int infoLevel, ref SERVICE_FAILURE_ACTIONS info);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChangeServiceConfig2W(IntPtr service, int infoLevel, ref SERVICE_FAILURE_ACTIONS_FLAG info);
    }
}
