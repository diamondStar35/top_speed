using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using TopSpeed.Server.Logging;
using TopSpeed.Server.Network;
using TopSpeed.Server.Config;
using TopSpeed.Server.Updates;
using Xunit;

namespace TopSpeed.Tests.Server.Updates
{
    /// <summary>
    /// An install approved while players are connected waits for them to leave, and the daily
    /// check keeps running while it waits. What that check does to the approval is the whole of
    /// what these cover: it is the one place where an update somebody asked for can quietly stop
    /// being one, hours after they asked and with nobody watching.
    /// </summary>
    [Trait("Category", "Behavior")]
    [Collection("Command sessions")]
    public class PendingInstallBehavior
    {
        /// <summary>A folder of its own, so no test reads a record another one left behind.</summary>
        private static string NewFolder()
        {
            var folder = Path.Combine(Path.GetTempPath(), "ts-sched-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static ServerUpdateScheduler NewScheduler(StartupUpdateMode mode, Logger? withLogger = null)
        {
            var logger = withLogger ?? new Logger(LogLevel.None, null, writeToConsole: false);
            return new ServerUpdateScheduler(
                new RaceServer(new RaceServerConfig(), logger),
                new ServerUpdateRunner(ServerUpdateConfig.Default, logger),
                logger,
                mode,
                () => { },
                NewFolder());
        }

        private static ServerUpdateCheckResult Available(string version)
        {
            return new ServerUpdateCheckResult
            {
                Outcome = ServerUpdateCheckOutcome.UpdateAvailable,
                VersionText = version,
                Update = new ServerUpdateInfo
                {
                    VersionText = version,
                    Version = ServerVersion.TryParse(version, out var parsed) ? parsed : default,
                    DownloadUrl = "https://example.invalid/" + version + ".zip",
                    AssetSizeBytes = 1024
                }
            };
        }

        /// <summary>Offers a version and approves it, which is what typing update twice does.</summary>
        private static ServerUpdateScheduler WithApprovedInstall(StartupUpdateMode mode, string version)
        {
            var scheduler = NewScheduler(mode);
            scheduler.ApplyCheckResult(Available(version), interactive: true);
            scheduler.TryApproveOffered(connectedPlayers: 1, out _, out _).Should().BeTrue();
            scheduler.GetStatus().State.Should().Be(UpdateSchedulerState.PendingInstall);
            return scheduler;
        }

        [Fact]
        public void Approving_on_an_empty_server_hands_the_install_to_the_caller_and_to_nobody_else()
        {
            // The caller is told to run it, and having been told, holds the only right to. A
            // force typed straight afterwards, or the scheduler thread waking to the pending
            // install, both find it taken. Before this the approval woke the scheduler and then
            // forced the install as well, and the two downloaded the same file at once.
            var scheduler = NewScheduler(StartupUpdateMode.Off);
            scheduler.ApplyCheckResult(Available("2026.8.9.4"), interactive: true);

            scheduler.TryApproveOffered(connectedPlayers: 0, out var approved, out var installNow).Should().BeTrue();

            approved!.VersionText.Should().Be("2026.8.9.4");
            installNow.Should().BeTrue();
            scheduler.TryForceNow(out _).Should().BeFalse("the install is already claimed");
        }

        [Fact]
        public void Approving_with_players_connected_leaves_the_install_to_the_scheduler()
        {
            // Somebody is racing, so the install waits for the server to empty, which is the
            // scheduler's job to watch for. The caller gets the approval to report and nothing
            // to run; forcing is still open to them, which is what --force is for.
            var scheduler = NewScheduler(StartupUpdateMode.Off);
            scheduler.ApplyCheckResult(Available("2026.8.9.4"), interactive: true);

            scheduler.TryApproveOffered(connectedPlayers: 2, out var approved, out var installNow).Should().BeTrue();

            approved!.VersionText.Should().Be("2026.8.9.4");
            installNow.Should().BeFalse();
            scheduler.GetStatus().State.Should().Be(UpdateSchedulerState.PendingInstall);
            scheduler.TryForceNow(out var forced).Should().BeTrue();
            forced!.VersionText.Should().Be("2026.8.9.4");
        }

        [Fact]
        public void Nothing_offered_means_nothing_to_approve()
        {
            var scheduler = NewScheduler(StartupUpdateMode.Off);

            scheduler.TryApproveOffered(connectedPlayers: 0, out var approved, out var installNow).Should().BeFalse();

            approved.Should().BeNull();
            installNow.Should().BeFalse();
        }

        [Fact]
        public void A_check_finding_the_same_version_leaves_the_approval_standing()
        {
            // The case that has to keep working: nothing changed, so the install somebody approved
            // is still the install they approved, and it goes in when the last player leaves.
            var scheduler = WithApprovedInstall(StartupUpdateMode.Notify, "2026.8.9.4");

            scheduler.ApplyCheckResult(Available("2026.8.9.4"), interactive: false);

            var status = scheduler.GetStatus();
            status.State.Should().Be(UpdateSchedulerState.PendingInstall);
            status.VersionText.Should().Be("2026.8.9.4");
        }

        [Fact]
        public void Notify_drops_an_approval_rather_than_installing_a_version_nobody_approved()
        {
            // What was approved was a version whose changes somebody read. A different one is not
            // covered by that, so it is dropped and the new one has to be approved in its own
            // right rather than going on in its place. Off takes this same branch.
            var scheduler = WithApprovedInstall(StartupUpdateMode.Notify, "2026.8.9.4");

            scheduler.ApplyCheckResult(Available("2026.8.9.5"), interactive: false);

            scheduler.GetStatus().State.Should().Be(UpdateSchedulerState.Idle);
        }

        [Fact]
        public void Auto_moves_the_approval_on_to_the_newer_version()
        {
            // Auto was set to take new versions by itself, so a newer one is what it was asked
            // for. It stays armed rather than dropping to nothing and waiting to be asked again.
            var scheduler = WithApprovedInstall(StartupUpdateMode.Auto, "2026.8.9.4");

            scheduler.ApplyCheckResult(Available("2026.8.9.5"), interactive: false);

            var status = scheduler.GetStatus();
            status.State.Should().Be(UpdateSchedulerState.PendingInstall);
            status.VersionText.Should().Be("2026.8.9.5");
        }

        [Fact]
        public void An_offer_nobody_approved_is_made_again_rather_than_kept()
        {
            // The opposite of an approval: an offer is only ever the first of two steps, so a
            // check that comes round while one is outstanding starts it over. Approving is then
            // still the second thing typed, and the changes are read again first.
            var scheduler = NewScheduler(StartupUpdateMode.Notify);
            scheduler.ApplyCheckResult(Available("2026.8.9.4"), interactive: true);
            scheduler.GetStatus().State.Should().Be(UpdateSchedulerState.Offered);

            scheduler.ApplyCheckResult(Available("2026.8.9.4"), interactive: false);

            scheduler.GetStatus().State.Should().Be(UpdateSchedulerState.Idle);
        }

        [Fact]
        public void A_failed_check_before_an_install_waits_before_asking_again()
        {
            // The server is empty and stays that way, and the player count is looked at every few
            // seconds, so without a pause of its own a server with no way out to the internet
            // asked, failed and logged a warning at each of those looks.
            using var site = new RefusingSite();
            var scheduler = WithApprovedInstall(StartupUpdateMode.Notify, "2026.8.9.4");
            scheduler.UseUpdater(site.NewUpdater());

            scheduler.Tick();
            scheduler.Tick();
            scheduler.Tick();

            site.TimesAsked.Should().Be(1);
            scheduler.GetStatus().State.Should().Be(UpdateSchedulerState.PendingInstall);
        }

        [Fact]
        public void Changing_the_architecture_changes_what_the_scheduler_installs()
        {
            // It used to keep looking for the old one until the server was restarted.
            using var before = new RefusingSite();
            using var after = new RefusingSite();
            var scheduler = WithApprovedInstall(StartupUpdateMode.Notify, "2026.8.9.4");
            scheduler.UseUpdater(before.NewUpdater());

            scheduler.UseUpdater(after.NewUpdater());
            scheduler.Tick();

            before.TimesAsked.Should().Be(0);
            after.TimesAsked.Should().Be(1);
        }

        [Fact]
        public void An_offer_for_the_old_architecture_does_not_outlive_it()
        {
            using var site = new RefusingSite();
            var scheduler = NewScheduler(StartupUpdateMode.Notify);
            scheduler.ApplyCheckResult(Available("2026.8.9.4"), interactive: true);

            scheduler.UseUpdater(site.NewUpdater());

            scheduler.GetStatus().State.Should().Be(UpdateSchedulerState.Idle);
        }

        [Fact]
        public void An_approval_that_is_dropped_is_said_to_be()
        {
            var log = Path.Combine(NewFolder(), "log.txt");
            using (var logger = new Logger(LogLevel.Info, log, writeToConsole: false))
            {
                var scheduler = NewScheduler(StartupUpdateMode.Notify, logger);
                scheduler.ApplyCheckResult(Available("2026.8.9.4"), interactive: true);
                scheduler.TryApproveOffered(connectedPlayers: 1, out _, out _);

                // The daily check, which comes round whether or not anybody has left.
                var upToDate = new ServerUpdateCheckResult { Outcome = ServerUpdateCheckOutcome.UpToDate };
                scheduler.ApplyCheckResult(upToDate, interactive: false);

                // And the day after, when there is nothing left to say it about.
                scheduler.ApplyCheckResult(upToDate, interactive: false);
            }

            File.ReadAllLines(log).Should().ContainSingle(line => line.Contains("no longer offered"));
        }

        /// <summary>Somewhere to look for updates that hangs up on whoever asks, and counts them.</summary>
        private sealed class RefusingSite : IDisposable
        {
            private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
            private int _timesAsked;

            public RefusingSite()
            {
                _listener.Start();
                _ = AnswerAsync();
            }

            public int TimesAsked => Volatile.Read(ref _timesAsked);

            public ServerUpdateRunner NewUpdater()
            {
                var address = "http://" + _listener.LocalEndpoint + "/";
                return new ServerUpdateRunner(
                    new ServerUpdateConfig(address, address, "{runtime}-{version}.zip", "win-x64", "TopSpeedUpdater", "TopSpeed.Server"),
                    new Logger(LogLevel.None, null, writeToConsole: false));
            }

            public void Dispose()
            {
                _listener.Stop();
            }

            private async Task AnswerAsync()
            {
                try
                {
                    while (true)
                    {
                        using var client = await _listener.AcceptTcpClientAsync();
                        Interlocked.Increment(ref _timesAsked);

                        var asked = new byte[4096];
                        _ = await client.GetStream().ReadAsync(asked);
                        await client.GetStream().WriteAsync(
                            Encoding.ASCII.GetBytes("HTTP/1.1 503 Unavailable\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
                    }
                }
                catch (SocketException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }
    }
}
