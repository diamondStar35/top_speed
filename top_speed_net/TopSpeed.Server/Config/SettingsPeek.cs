using System;
using System.IO;
using System.Text.Json;

namespace TopSpeed.Server.Config
{
    /// <summary>
    /// Single settings read straight from a folder's settings file, for a copy of the program
    /// that is not that folder's server.
    ///
    /// Not through the settings store, because the store writes a fresh settings file when it
    /// finds none, and doing that while elevated would leave the server a file its own account
    /// may not be able to rewrite later. A folder with no settings yet, or with some that cannot
    /// be read, is not worth failing over, so it reports nothing.
    /// </summary>
    internal static class ServerSettingsPeek
    {
        /// <summary>The configured port, or 0 where there is none to be read.</summary>
        public static int ReadPort(string directory)
        {
            var port = 0;
            Read(directory, "port", value => value.TryGetInt32(out port));
            return port;
        }

        /// <summary>The configured language, or null where there is none to be read.</summary>
        public static string? ReadLanguage(string directory)
        {
            string? language = null;
            Read(directory, "language", value => language = value.GetString());
            return string.IsNullOrWhiteSpace(language) ? null : language.Trim();
        }

        private static void Read(string directory, string name, Action<JsonElement> use)
        {
            try
            {
                var path = Path.Combine(directory, "settings.json");
                if (!File.Exists(path))
                    return;

                using var document = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                        continue;

                    use(property.Value);
                    return;
                }
            }
            catch (JsonException)
            {
            }
            catch (InvalidOperationException)
            {
                // Something other than the kind of value it should be.
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
