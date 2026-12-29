using System;
using System.ComponentModel;
using System.Diagnostics;
using TopSpeed.Localization;
using TopSpeed.Server.Logging;

namespace TopSpeed.Server.Service
{
    internal enum ServiceAction
    {
        Status,
        Install,
        Uninstall,
        Start,
        Stop,
        Restart
    }

    /// <summary>
    /// Carries out a service action on behalf of whoever asked, obtaining the rights to do it
    /// if they are needed and this process does not have them.
    ///
    /// Elevation belongs here rather than deeper down because only a process a person launched
    /// themselves may ask for it. A service cannot show a consent prompt, so a running server
    /// must never be the thing that tries; the copy the owner started is.
    /// </summary>
    internal static class ServiceCommands
    {
        private const int ErrorCancelled = 1223;

        private static readonly ServiceAction[] AllActions =
        {
            ServiceAction.Status,
            ServiceAction.Install,
            ServiceAction.Uninstall,
            ServiceAction.Start,
            ServiceAction.Stop,
            ServiceAction.Restart
        };

        public static int Execute(ServiceAction action, string directory, bool startAutomatically)
        {
            var manager = ServiceManagers.ForCurrentPlatform();

            if (action == ServiceAction.Status)
            {
                ConsoleSink.WriteLine(Describe(manager.Query(directory)));
                return 0;
            }

            var result = action switch
            {
                ServiceAction.Install => manager.Install(directory, startAutomatically),
                ServiceAction.Uninstall => manager.Uninstall(directory),
                ServiceAction.Start => manager.Start(directory),
                ServiceAction.Stop => manager.Stop(directory),
                ServiceAction.Restart => manager.Restart(directory),
                _ => ServiceActionResult.Failed(string.Empty)
            };

            if (result.NeedsElevation && OperatingSystem.IsWindows())
                return Elevate(action, directory);

            ConsoleSink.WriteLine(result.Message);
            return result.ExitCode;
        }

        /// <summary>
        /// Runs this same program again for the one action, with the rights this one cannot
        /// have. A process cannot be granted them while it is running: on Windows the token is
        /// settled when a process is created, so a second process is the only way, and the
        /// consent prompt belongs to the system, meaning nothing here sees or asks for a
        /// password.
        ///
        /// That copy is hidden and reports by finishing. A window of its own would be a second
        /// place to read and a second thing to dismiss, for a job nobody needs to watch.
        /// </summary>
        private static int Elevate(ServiceAction action, string directory)
        {
            ConsoleSink.WriteLine(LocalizationService.Mark("This needs administrator rights."));

            try
            {
                var info = new ProcessStartInfo
                {
                    FileName = ServiceIdentity.ExecutablePathFor(directory),
                    WorkingDirectory = directory,
                    // Both are required together: the verb is only honoured by the shell, and
                    // the shell is only used when the process is not started directly.
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                info.ArgumentList.Add(FlagFor(action));

                using var process = Process.Start(info);
                if (process == null)
                    return 1;

                process.WaitForExit();

                // What happened is read back off the service rather than carried between the
                // two processes. It needs no channel and cannot disagree with the truth, and it
                // is checked rather than taken on the exit code alone.
                //
                // Why it did not happen cannot be read back, and that copy said so where nobody
                // could see it, so its exit code says which failure it was.
                var status = ServiceManagers.ForCurrentPlatform().Query(directory);
                var done = process.ExitCode == 0 && Achieved(action, status);

                ConsoleSink.WriteLine(done
                    ? Confirm(action, status)
                    : (OperatingSystem.IsWindows() ? WindowsServiceManager.ExplainExitCode(process.ExitCode) : null)
                        ?? LocalizationService.Translate(LocalizationService.Mark("That did not finish.")));

                return done ? 0 : 1;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
            {
                ConsoleSink.WriteLine(LocalizationService.Mark("Cancelled. Nothing was changed."));
                return 1;
            }
            catch (Win32Exception ex)
            {
                ConsoleSink.WriteLine(ex.Message);
                return 1;
            }
        }

        private static bool Achieved(ServiceAction action, ServiceStatus status)
        {
            return action switch
            {
                ServiceAction.Install => status.IsInstalled,
                ServiceAction.Uninstall => status.State == ServiceInstallState.NotInstalled,
                _ => true
            };
        }

        /// <summary>
        /// What to say once it is done.
        ///
        /// A removal has to say so in its own words. What it leaves behind is exactly the state
        /// of a folder that never had a service, so describing that state would answer a request
        /// to remove something with what sounds like a complaint that there was nothing there.
        /// Everything else is confirmed by describing where it now stands, which is both true
        /// and the thing somebody wanted to know.
        /// </summary>
        private static string Confirm(ServiceAction action, ServiceStatus status)
        {
            if (action == ServiceAction.Uninstall)
            {
                return LocalizationService.Translate(LocalizationService.Mark(
                    "The service has been removed."));
            }

            return Describe(status);
        }

        /// <summary>
        /// What to run, on a system where the service can only be reached with root.
        ///
        /// Short because it is read often: every service command typed without sudo answers with
        /// this, and during any session spent setting a server up that is many times. It used to
        /// carry a warning against running the server itself as root as well, which is a
        /// different mistake made at a different moment and now says so there instead. Advice
        /// about something you are not doing is noise the second time and every time after.
        ///
        /// The command is built here rather than written inside the sentence. sudo is spelled the
        /// same in every language and a path has no translation, so carrying either into a
        /// translated string is how one comes back rewritten in a form only a stranger's machine
        /// would refuse. The path is absolute and quoted so it can be pasted from anywhere.
        /// </summary>
        public static string RootNeeded(string directory, ServiceAction action)
        {
            var command = "  sudo \"" + ServiceIdentity.ExecutablePathFor(directory) + "\" " + FlagFor(action);

            return LocalizationService.Format(
                LocalizationService.Mark("This needs root. Run:\n{0}"),
                command);
        }

        /// <summary>
        /// Said when the server itself is started as root, which is the moment it is about to
        /// matter and the only moment it is worth saying.
        ///
        /// It names no command. Somebody who reached this was trying to start a server, not
        /// install a service, and answering with the install command would be a guess at what
        /// they meant that is wrong as often as it is right.
        /// </summary>
        public static string DoNotRunAsRoot()
        {
            return LocalizationService.Translate(LocalizationService.Mark(
                "The server shouldn't be run with sudo. As root, it would leave files in this folder that your own account cannot replace when the server updates."));
        }

        /// <summary>
        /// The option for an action, worded the way the console's <c>service</c> command is, so
        /// <c>service start</c> typed inside and <c>--service-start</c> typed outside read alike.
        /// </summary>
        public static string FlagFor(ServiceAction action)
        {
            return "--service-" + VerbFor(action);
        }

        /// <summary>
        /// Accepts the words in either order, so nobody has to remember which way round they go.
        /// The other order, <c>--start-service</c>, is also what these were first called.
        /// </summary>
        public static bool TryParseFlag(string argument, out ServiceAction action)
        {
            foreach (var candidate in AllActions)
            {
                var verb = VerbFor(candidate);
                if (string.Equals(argument, "--service-" + verb, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(argument, "--" + verb + "-service", StringComparison.OrdinalIgnoreCase))
                {
                    action = candidate;
                    return true;
                }
            }

            action = ServiceAction.Status;
            return false;
        }

        private static string VerbFor(ServiceAction action)
        {
            return action switch
            {
                ServiceAction.Install => "install",
                ServiceAction.Uninstall => "uninstall",
                ServiceAction.Start => "start",
                ServiceAction.Stop => "stop",
                ServiceAction.Restart => "restart",
                _ => "status"
            };
        }

        public static string Describe(ServiceStatus status)
        {
            switch (status.State)
            {
                // Linux without systemd: a container, or one of the few that use something else.
                case ServiceInstallState.Unsupported:
                    return LocalizationService.Translate(LocalizationService.Mark(
                        "On Linux the server can only be a service where the system uses systemd, and this one does not."));

                case ServiceInstallState.NotInstalled:
                    return LocalizationService.Translate(LocalizationService.Mark("Not installed as a service."));

                case ServiceInstallState.Running:
                    return LocalizationService.Format(
                        LocalizationService.Mark("Installed as \"{0}\" and running. Starts with the machine: {1}."),
                        status.Name,
                        YesOrNo(status.StartsAutomatically));

                // Anything else is one of the paused states, which this service never enters:
                // starting and stopping are already reported as running and stopped, and pausing
                // was never offered. Were one to arrive, it is a service not serving anybody, so
                // stopped is the true reading as well as the only one worth a sentence.
                default:
                    return LocalizationService.Format(
                        LocalizationService.Mark("Installed as \"{0}\" and stopped. Starts with the machine: {1}."),
                        status.Name,
                        YesOrNo(status.StartsAutomatically));
            }
        }

        private static string YesOrNo(bool value)
        {
            return value
                ? LocalizationService.Translate(LocalizationService.Mark("yes"))
                : LocalizationService.Translate(LocalizationService.Mark("no"));
        }
    }
}
