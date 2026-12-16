using Moq;
using Salvager.Abstractions;
using Salvager.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Tests
{
    public sealed class NoteStorageTestContext
    {
        public readonly Dictionary<string, string> Files = new();
        public readonly Mock<IFileSystem> FileSystem = new();
        public readonly Mock<ILogger> Logger = new();
        public readonly Mock<IClock> Clock = new();

        public readonly string Root = Path.Combine(
            Path.GetTempPath(),
            "SalvagerTests",
            Guid.NewGuid().ToString());

        public readonly DateTime CurrentTime =
            new DateTime(2027, 12, 12, 12, 12, 12);

        public NoteStorageTestContext()
        {
            Clock.Setup(clock => clock.GetCurrentTime())
                .Returns(CurrentTime);

            FileSystem.Setup(fs => fs.DirectoryExists(
                It.IsAny<string>()))
                .Returns(true);

            FileSystem.Setup(fs => fs.GetFiles(Root, "*.md"))
                .Returns(() => Files.Keys
                    .Where(path =>
                        Path.GetDirectoryName(path) == Root &&
                        Path.GetExtension(path).Equals(
                            ".md",
                            StringComparison.OrdinalIgnoreCase))
                    .ToArray());

            FileSystem.Setup(fs => fs.CombinePath(
                It.IsAny<string>(),
                It.IsAny<string>()))
                .Returns<string, string>((directory, name) =>
                    Path.Combine(directory, name));

            FileSystem.Setup(fs => fs.GetFileNameWithoutExtension(
                It.IsAny<string>()))
                .Returns<string>(path =>
                    Path.GetFileNameWithoutExtension(path));

            FileSystem.Setup(fs => fs.GetInvalidFileNameChars())
                .Returns(Path.GetInvalidFileNameChars());

            FileSystem.Setup(fs => fs.FileExists(
                It.IsAny<string>()))
                .Returns<string>(path => Files.ContainsKey(path));

            FileSystem.Setup(fs => fs.ReadAllText(
                It.IsAny<string>()))
                .Returns<string>(path =>
                {
                    if (!Files.TryGetValue(path, out string? text))
                    {
                        throw new FileNotFoundException(null, path);
                    }

                    return text;
                });

            FileSystem.Setup(fs => fs.WriteAllText(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Encoding>()))
                .Callback<string, string, Encoding>(
                    (path, text, encoding) =>
                    {
                        Files[path] = text;
                    });

            FileSystem.Setup(fs => fs.DeleteFile(
                It.IsAny<string>()))
                .Callback<string>(path =>
                {
                    Files.Remove(path);
                });

            FileSystem.Setup(fs => fs.MoveFile(
                It.IsAny<string>(),
                It.IsAny<string>()))
                .Callback<string, string>((source, destination) =>
                {
                    if (!Files.ContainsKey(source))
                    {
                        throw new FileNotFoundException(
                            null, source);
                    }

                    if (Files.ContainsKey(destination))
                    {
                        throw new IOException(
                            "Destination already exists");
                    }

                    Files[destination] = Files[source];
                    Files.Remove(source);
                });

            FileSystem.Setup(fs => fs.ReplaceFile(
                It.IsAny<string>(),
                It.IsAny<string>()))
                .Callback<string, string>((source, destination) =>
                {
                    if (source == destination)
                    {
                        throw new IOException(
                            "Paths must be different");
                    }

                    if (!Files.ContainsKey(source))
                    {
                        throw new FileNotFoundException(
                            null, source);
                    }

                    if (!Files.ContainsKey(destination))
                    {
                        throw new FileNotFoundException(
                            null, destination);
                    }

                    Files[destination] = Files[source];
                    Files.Remove(source);
                });
        }

        public string NotePath(string title)
        {
            return Path.Combine(Root, title + ".md");
        }

        public NoteService CreateService()
        {
            return new NoteService(
                FileSystem.Object,
                Logger.Object,
                Clock.Object,
                Root);
        }

        public string BuildStoredFile(
            Guid id,
            string body,
            string newLine = "\n",
            bool addSeparatorLine = true)
        {
            string timestamp = CurrentTime.ToString(
                "O", CultureInfo.InvariantCulture);

            string yaml = string.Join(newLine, new[]
            {
                "---",
                $"id: {id}",
                "title: Existing note",
                $"createdAt: {timestamp}",
                $"updatedAt: {timestamp}",
                "---"
            });

            string separator = addSeparatorLine
                ? newLine + newLine
                : newLine;

            return yaml + separator + body;
        }
    }
}
