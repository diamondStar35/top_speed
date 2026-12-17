using System;
using TopSpeed.Server.Service;

namespace TopSpeed.Server.CommandLine
{
    /// <summary>
    /// Refuses a command line the server does not understand, before it does anything else.
    ///
    /// It used to ignore what it did not recognise, and any option at all means "start a
    /// server". So a mistyped service option started an ordinary server in its place, which
    /// says nothing about the mistake and looks like the option did something. Typed with sudo
    /// to reach the service, it started that server as root, the one thing the server works
    /// hardest to keep from happening.
    /// </summary>
    internal static class CommandLineCheck
    {
        private static readonly string[] Flags = { "--help", "-h", "--attach", "--service" };
        private static readonly string[] ValueOptions = { "--port", "--max-players", "--motd", "--log-level", "--log", "--log-file" };

        /// <summary>
        /// The first argument the server does not understand, or null when it understands them
        /// all. An option that takes a value counts as not understood when the value is missing:
        /// that used to be ignored, leaving the setting as it was while looking changed.
        /// </summary>
        public static string? FindInvalid(string[] args)
        {
            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                var equals = arg.StartsWith("--", StringComparison.Ordinal) ? arg.IndexOf('=') : -1;
                var name = equals > 0 ? arg.Substring(0, equals) : arg;

                // Both --port 28630 and --port=28630 are read.
                if (IsOneOf(name, ValueOptions))
                {
                    if (equals > 0 ? equals == arg.Length - 1 : i + 1 >= args.Length)
                        return arg;

                    if (equals < 0)
                        i++;
                    continue;
                }

                if (equals < 0 && (IsOneOf(arg, Flags) || ServiceCommands.TryParseFlag(arg, out _)))
                    continue;

                return arg;
            }

            return null;
        }

        private static bool IsOneOf(string arg, string[] names)
        {
            foreach (var name in names)
            {
                if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}
