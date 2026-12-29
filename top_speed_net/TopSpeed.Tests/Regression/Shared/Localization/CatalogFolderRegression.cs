using System;
using System.IO;
using System.Text;
using TopSpeed.Localization;
using Xunit;

namespace TopSpeed.Tests
{
    [Trait("Category", "Regression")]
    public sealed class CatalogFolderRegressionTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "topspeed-languages-" + Guid.NewGuid().ToString("N"));

        // Windows finds "pt-BR" when asked for "pt-br" either way; "pt_BR" also fails there without the folder search.
        [Theory]
        [InlineData("pt-br")]
        [InlineData("pt-BR")]
        [InlineData("pt_BR")]
        public void CatalogFolder_ShouldBeFoundHoweverItsNameIsWritten(string folder)
        {
            WriteCatalog(folder, "Hello", "Olá");

            CatalogLocalizer.Create("pt-br", _root).Translate("Hello").Should().Be("Olá");
        }

        [Fact]
        public void AnotherRegionsCatalog_ShouldNotBeUsed()
        {
            WriteCatalog("pt-PT", "Hello", "Olá");

            CatalogLocalizer.Create("pt-br", _root).Translate("Hello").Should().Be("Hello");
        }

        [Fact]
        public void MissingLanguagesFolder_ShouldLeaveTextUntranslated()
        {
            CatalogLocalizer.Create("pt-br", _root).Translate("Hello").Should().Be("Hello");
        }

        public void Dispose()
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }

        private void WriteCatalog(string folder, string source, string translation)
        {
            var header = Encoding.UTF8.GetBytes("Content-Type: text/plain; charset=UTF-8\n");
            var original = Encoding.UTF8.GetBytes(source);
            var translated = Encoding.UTF8.GetBytes(translation);
            var directory = Directory.CreateDirectory(Path.Combine(_root, folder)).FullName;

            // The smallest valid .mo file: a header, two string tables, then the strings themselves.
            using var writer = new BinaryWriter(File.Create(Path.Combine(directory, "messages.mo")));
            const int originals = 28;
            const int translations = originals + 16;
            const int strings = translations + 16;
            foreach (var value in new[] { unchecked((int)0x950412de), 0, 2, originals, translations, 0, strings })
                writer.Write(value);

            var offset = strings;
            foreach (var text in new[] { Array.Empty<byte>(), original, header, translated })
            {
                writer.Write(text.Length);
                writer.Write(offset);
                offset += text.Length + 1;
            }

            foreach (var text in new[] { Array.Empty<byte>(), original, header, translated })
            {
                writer.Write(text);
                writer.Write((byte)0);
            }
        }
    }
}
