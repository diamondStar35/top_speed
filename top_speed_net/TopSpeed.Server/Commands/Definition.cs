using System;
using TopSpeed.Localization;

namespace TopSpeed.Server.Commands
{
    internal sealed class CommandDefinition
    {
        private readonly Action<string> _execute;
        private readonly string? _words;

        public CommandDefinition(string name, string description, Action execute)
            : this(name, description, WithoutArguments(execute))
        {
        }

        /// <summary>
        /// For commands that take options. Everything after the command name is passed through
        /// untouched; most commands do not care and use the parameterless form.
        /// </summary>
        /// <param name="words">
        /// The words the command takes, put where the description says {0}. They are kept out of
        /// the sentence because it is translated and they are typed: a word the server
        /// understands only in English must not come out in another language.
        /// </param>
        public CommandDefinition(string name, string description, Action<string> execute, string? words = null)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Command name is required.", nameof(name));
            if (string.IsNullOrWhiteSpace(description))
                throw new ArgumentException("Command description is required.", nameof(description));

            Name = name.Trim();
            Description = description.Trim();
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _words = words;
        }

        public string Name { get; }

        /// <summary>
        /// The description in the language in use now, which can change while the server runs.
        /// </summary>
        public string Describe()
        {
            return _words == null
                ? LocalizationService.Translate(Description)
                : LocalizationService.Format(Description, _words);
        }
        public string Description { get; }

        public void Execute(string arguments = "")
        {
            _execute(arguments ?? string.Empty);
        }

        private static Action<string> WithoutArguments(Action execute)
        {
            if (execute == null)
                throw new ArgumentNullException(nameof(execute));

            return _ => execute();
        }
    }
}
