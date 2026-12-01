using Moq;
using Salvager.Services;
using System;
using System.Collections.Generic;
using System.Text;

namespace Tests
{
    public class NoteMigrationTests
    {
        private readonly NoteStorageTestContext _context = new();

        [Fact]
        public void Migration_UsesFileNameAndKeepsFirstLine()
        {
            string path = _context.NotePath("Meeting notes");
            string originalContent = "111\n222\n333";

            _context.Files[path] = originalContent;

            NoteService service = _context.CreateService();
            var note = Assert.Single(service.LoadAll());

            Assert.Equal("Meeting notes", note.Title);
            Assert.Equal(originalContent, note.Content);
            Assert.NotEqual(Guid.Empty, note.Id);
            Assert.Equal(_context.CurrentTime, note.CreatedAt);
            Assert.Equal(_context.CurrentTime, note.UpdatedAt);
            Assert.True(_context.Files.ContainsKey(path));
        }

        [Theory]
        [InlineData("")]
        [InlineData("Only one line")]
        [InlineData("\nFirst visible line")]
        [InlineData("111\r\n222\r\n333\r\n")]
        public void Migration_KeepsAllOriginalContent(string content)
        {
            string path = _context.NotePath("Imported");
            _context.Files[path] = content;

            NoteService service = _context.CreateService();
            var note = Assert.Single(service.LoadAll());

            Assert.Equal("Imported", note.Title);
            Assert.Equal(content, note.Content);
        }

        [Fact]
        public void Migration_ExistingFrontmatter_IsNotRewritten()
        {
            string path = _context.NotePath("Existing");

            string originalFile = _context.BuildStoredFile(
                Guid.NewGuid(), "Content");

            _context.Files[path] = originalFile;

            _context.CreateService();

            Assert.Equal(originalFile, _context.Files[path]);

            _context.FileSystem.Verify(fs => fs.WriteAllText(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Encoding>()), Times.Never);
        }

        [Fact]
        public void Migration_TripleDashWithText_IsPlainContent()
        {
            string path = _context.NotePath("Plain");
            string content =
                "--- this is ordinary text\nSecond line";

            _context.Files[path] = content;

            NoteService service = _context.CreateService();
            var note = Assert.Single(service.LoadAll());

            Assert.Equal(content, note.Content);
        }

        [Fact]
        public void Migration_SecondStart_DoesNotChangeFileOrId()
        {
            string path = _context.NotePath("Imported");
            _context.Files[path] = "Content";

            NoteService firstService = _context.CreateService();

            Guid firstId = Assert.Single(
                firstService.LoadAll()).Id;

            string firstFile = _context.Files[path];

            _context.FileSystem.Invocations.Clear();

            NoteService secondService = _context.CreateService();

            Guid secondId = Assert.Single(
                secondService.LoadAll()).Id;

            Assert.Equal(firstId, secondId);
            Assert.Equal(firstFile, _context.Files[path]);

            _context.FileSystem.Verify(fs => fs.WriteAllText(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Encoding>()), Times.Never);
        }

        [Fact]
        public void Migration_WhenWritingFails_KeepsOriginal()
        {
            string path = _context.NotePath("Imported");
            string originalContent = "Important original";

            _context.Files[path] = originalContent;

            var expectedError = new IOException("Write failed");

            _context.FileSystem.Setup(fs => fs.WriteAllText(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Encoding>()))
                .Callback<string, string, Encoding>(
                    (temporaryPath, content, encoding) =>
                    {
                        _context.Files[temporaryPath] = "Partial";
                        throw expectedError;
                    });

            var actualError = Assert.Throws<IOException>(() =>
            {
                _context.CreateService();
            });

            Assert.Same(expectedError, actualError);
            Assert.Equal(originalContent, _context.Files[path]);
            Assert.Single(_context.Files);

            _context.FileSystem.Verify(fs => fs.ReplaceFile(
                It.IsAny<string>(),
                It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public void Migration_WhenReplaceFails_KeepsOriginal()
        {
            string path = _context.NotePath("Imported");
            string originalContent = "Important original";

            _context.Files[path] = originalContent;

            var expectedError = new IOException("Replace failed");

            _context.FileSystem.Setup(fs => fs.ReplaceFile(
                It.IsAny<string>(), path))
                .Throws(expectedError);

            var actualError = Assert.Throws<IOException>(() =>
            {
                _context.CreateService();
            });

            Assert.Same(expectedError, actualError);
            Assert.Equal(originalContent, _context.Files[path]);
            Assert.Single(_context.Files);
        }

        [Fact]
        public void Migration_WhenSuccessful_RemovesTemporaryFile()
        {
            string path = _context.NotePath("Imported");
            _context.Files[path] = "Original content";

            _context.CreateService();

            Assert.Single(_context.Files);
            Assert.True(_context.Files.ContainsKey(path));

            _context.FileSystem.Verify(fs => fs.ReplaceFile(
                It.Is<string>(source =>
                    Path.GetExtension(source) == ".tmp"),
                path), Times.Once);
        }
    }
}
