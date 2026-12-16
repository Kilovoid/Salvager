using Avalonia.Controls;
using Avalonia.Platform;
using Salvager.Abstractions;
using Salvager.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Xml.Serialization;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using YamlDotNet.Core;

namespace Salvager.Services
{
    public class NoteService : INoteService
    {
        private readonly string _notesDirectory;

        private readonly IFileSystem _fileSystem;

        private readonly IClock _clock;

        private readonly ILogger _logger;

        private static readonly IDeserializer _deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();
        private static readonly ISerializer _serializer = new SerializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
            .Build();

        public NoteService(IFileSystem fileSystem, string? customDirectory = null): this(
            fileSystem,
            new RealLogger(),
            new ClockService(),
            customDirectory) { }

        public NoteService(IFileSystem fileSystem, ILogger logger, IClock clock, string? customDirectory = null)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _notesDirectory = customDirectory ??
                Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Salvager",
                "Notes"
                );
            if (!_fileSystem.DirectoryExists(_notesDirectory))
                _fileSystem.CreateDirectory(_notesDirectory);
            MigrateOldFiles();
        }

        public NoteService() : this(new RealFileSystem(), null) { }
        public NoteService(string? customDirectory) : this(new RealFileSystem(), customDirectory) { }

        private static NoteMetadata PrepareMetadata(Guid currentId, Note note)
        {
            var metadata = new NoteMetadata
            {
                Id = currentId,
                Title = note.Title,
                CreatedAt = note.CreatedAt,
                UpdatedAt = note.UpdatedAt
            };
            return metadata;
        }

        public Note CreateNote(string title)
        {

            if (string.IsNullOrEmpty(title))
            {
                throw new ArgumentNullException("Title cannot be null", nameof(title));
            }
            if (string.IsNullOrWhiteSpace(title))
            {
                throw new ArgumentNullException("Title cannot be blank", nameof(title));
            }
            char[] invalidChars = _fileSystem.GetInvalidFileNameChars();
            foreach (char c in invalidChars)
            {
                title = title.Replace(c, '_');
            }
            Note newNote = new Note(title, "");
            return newNote;
        }

        public void SaveNote(Note currentNote)
        {
            if (currentNote == null)
            {
                throw new ArgumentNullException(nameof(currentNote));
            }
            if (string.IsNullOrWhiteSpace(currentNote.Title))
            {
                throw new ArgumentException("Title cannot be blank!", nameof(currentNote));
            }
            if (string.IsNullOrEmpty(currentNote.Title))
            {
                throw new ArgumentException("Title cannot be empty!", nameof(currentNote));
            }

            Guid currentId;
            if (currentNote.Id == Guid.Empty)
            {
                currentId = Guid.NewGuid();
            }
            else
            {
                currentId = currentNote.Id;
            }

            string? oldFilePath = FindNoteFileById(currentNote.Id);
            string sanitized = SanitizeName(currentNote.Title);
            string newFileName = sanitized + ".md";
            string newFilePath = _fileSystem.CombinePath(_notesDirectory, newFileName);
            string tempFilePath = _fileSystem.CombinePath(_notesDirectory, $"{Guid.NewGuid()}.tmp");

            if (_fileSystem.FileExists(newFilePath) && oldFilePath != newFilePath)
            {
                newFileName = GetUniqueFileName(sanitized);

            }

            newFilePath = _fileSystem.CombinePath(_notesDirectory, newFileName);

            DateTime updatedAt = _clock.GetCurrentTime();
            NoteMetadata metadata = PrepareMetadata(currentId, currentNote);
            string metaTitle = _fileSystem.GetFileNameWithoutExtension(newFilePath);
            metadata.Title = metaTitle;
            metadata.UpdatedAt = updatedAt;

            string fileContent = BuildFileContent(metadata, currentNote);

            try
            {
                _fileSystem.WriteAllText(tempFilePath, fileContent, Encoding.UTF8);
                if (_fileSystem.FileExists(newFilePath))
                {
                    _fileSystem.ReplaceFile(tempFilePath, newFilePath);
                }
                else
                {
                    _fileSystem.MoveFile(tempFilePath, newFilePath);

                    if (oldFilePath != null)
                    {
                        try
                        {
                            _fileSystem.DeleteFile(oldFilePath);
                        }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                        {
                            try
                            {
                                _fileSystem.DeleteFile(newFilePath);
                            }
                            catch (IOException exc)
                            {
                                _logger.Log($"Unable to restore file to original state: {oldFilePath} {exc.Message}");
                            }
                            catch (UnauthorizedAccessException exc)
                            {
                                _logger.Log($"Unable to access file and restore it: {oldFilePath} {exc.Message}");
                            }
                            throw;
                        }

                    }
                }

                currentNote.Title = metaTitle;
                currentNote.Id = currentId;
                currentNote.UpdatedAt = updatedAt;
            }
            finally
            {
                TryDeleteTempFile(tempFilePath);
            }
        }

        public void DeleteNote(Guid noteId)
        {
            if (noteId == Guid.Empty)
            {
                throw new ArgumentNullException($"Id ({noteId}) cannot be null!");
            }
            if (!_fileSystem.DirectoryExists(_notesDirectory))
            {
                throw new DirectoryNotFoundException($"Directory {_notesDirectory} does not exist");
            }
            string? targetFile = null;
            foreach (string filePath in _fileSystem.GetFiles(_notesDirectory, "*.md"))
            {
                try
                {
                    string content = _fileSystem.ReadAllText(filePath);
                    var (note, _) = ParseFileContent(content);
                    if (note.Id == noteId)
                    {
                        targetFile = filePath;
                        break;
                    }
                }
                catch (IOException ex)
                {
                    _logger.Log($"Cannot read file {filePath}: {ex.Message}");
                    continue;
                }
                catch (InvalidDataException ex)
                {
                    _logger.Log($"Invalid format in file {filePath}: {ex.Message}");
                    continue;
                }
                catch (YamlException ex)
                {
                    _logger.Log($"Invalid YAML in file {filePath}: {ex.Message}");
                    continue;
                }
            }
            if (targetFile == null)
            {
                throw new FileNotFoundException($"Note with ID {noteId} is not found");
            }
            
            try
            {
                _fileSystem.DeleteFile(targetFile);
            }
            catch (IOException ex)
            {
                _logger.Log($"Failed to delete file {targetFile} : {ex.Message}");
                throw;
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.Log($"Access denied to file {targetFile} : {ex.Message}");
                throw;
            }
        }

        public List<Note> LoadAll()
        {
            List<Note> notesToLoad = new List<Note>();
            if (!_fileSystem.DirectoryExists(_notesDirectory))
            {
                _fileSystem.CreateDirectory(_notesDirectory);
                return new List<Note>();
            }

            string[] mdFiles = _fileSystem.GetFiles(_notesDirectory, "*.md");
            foreach (string mdFile in mdFiles)
            {
                try
                {
                    string content = _fileSystem.ReadAllText(mdFile);
                    var (note, _) = ParseFileContent(content);
                    notesToLoad.Add(note);
                }
                catch (UnauthorizedAccessException ex)
                {
                    _logger.Log($"Can't access file {mdFile} : {ex.Message}");
                    continue;
                } 
                catch (FileNotFoundException ex)
                {
                    _logger.Log($"File {mdFile} has not been found {ex.Message}");
                    continue;
                }
                catch (Exception ex)
                {
                    _logger.Log($"Error loading {mdFile} : {ex.Message}");
                    continue;
                }
            }
            return notesToLoad;
        }

        public Note LoadNote(Guid noteId)
        {
            if (noteId == Guid.Empty)
            {
                throw new ArgumentNullException("Guid cannot be null", nameof(noteId)); 
            }
            if (!_fileSystem.DirectoryExists(_notesDirectory))
            {
                throw new DirectoryNotFoundException($"Directory {_notesDirectory} does not exist");
            }
            foreach(string filePath in _fileSystem.GetFiles(_notesDirectory, "*.md"))
            {
                try
                {
                    string content = _fileSystem.ReadAllText(filePath);
                    var (note, _) = ParseFileContent(content);
                    if (note.Id == noteId)
                    {
                        return note;
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    _logger.Log($"Can't access the file {filePath} : {ex.Message}");
                    continue;
                }
                catch (Exception ex)
                {
                    _logger.Log($"Unable to load note {filePath} : {ex.Message}");
                    continue;
                }
            }
            throw new FileNotFoundException($"Note with ID {noteId} does not exist");
        }

        private Note? LoadNoteByFilePath(string filePath)
        {
            try
            {
                string content = _fileSystem.ReadAllText(filePath);
                var (note, _) = ParseFileContent(content);
                return note;
            }
            catch { return null; }
        }

        //вспомогательные методы

        private string BuildFileContent(NoteMetadata metadata, Note note)
        {
            string frontmatter = _serializer.Serialize(metadata);
            return $"---\n{frontmatter}---\n\n{note.Content}";
        }

        private string BuildFileContent(Note note)
        {
            var metadata = new NoteMetadata
            {
                Id = note.Id,
                Title = note.Title,
                CreatedAt = note.CreatedAt,
                UpdatedAt = note.UpdatedAt
            };
            string frontmatter = _serializer.Serialize(metadata);
            return $"---\n{frontmatter}---\n\n{note.Content}";
        }

        private (Note, string contentBody) ParseFileContent(string fileContent)
        {
            //Надо проверить, что первая строка = ---, далее искать строку отдельную, состоящую только из ---
            string yamlDivider = "---";
            string? firstLine;
            bool dividerFound = false;
            using StringReader reader = new StringReader(fileContent);
            firstLine = reader.ReadLine();

            if (!string.Equals(yamlDivider, firstLine)) throw new InvalidDataException("No frontmatter found");

            StringBuilder yamlBuilder = new StringBuilder();
            while(reader.Peek() != -1 && !dividerFound)
            {
                string endCandidate = reader.ReadLine();
                if (string.Equals("---", endCandidate))
                {
                    dividerFound = true;
                }
                else
                {
                    yamlBuilder.AppendLine(endCandidate);
                }
            }

            if (!dividerFound) throw new InvalidDataException("Unclosed frontmatter");

            string yaml = yamlBuilder.ToString();
            string body = reader.ReadToEnd();

            int newLineIndex = body.IndexOf("\n");
            string beforeNewLine;
            if (newLineIndex != -1)
            {
                beforeNewLine = body.Substring(0, newLineIndex);

                if (string.IsNullOrWhiteSpace(beforeNewLine))
                {
                    body = body.Substring(newLineIndex + 1);
                }
            }

            var metadata = _deserializer.Deserialize<NoteMetadata>(yaml);
            var note = new Note(metadata.Id,
                metadata.Title, body, metadata.CreatedAt, metadata.UpdatedAt);

            return (note, body);
        }

        private static bool HasFrontmatter(string fileContent)
        {
            using StringReader reader = new StringReader(fileContent);
            string? firstLine = reader.ReadLine();

            return string.Equals(firstLine, "---", StringComparison.Ordinal);
        }

        private void MigrateOldFiles()
        {
            foreach (string filePath in _fileSystem.GetFiles(_notesDirectory, "*.md"))
            {
                string content = _fileSystem.ReadAllText(filePath);
                if (HasFrontmatter(content)) //недостаточно
                {
                    continue;
                }

                using var reader = new StringReader(content);
                string title = _fileSystem.GetFileNameWithoutExtension(filePath);
                if (string.IsNullOrWhiteSpace(title))
                {
                    title = "Untitled";
                }
                title = SanitizeName(title);
                string body = reader.ReadToEnd();
                DateTime currentTime = _clock.GetCurrentTime();
                var note = new Note(Guid.NewGuid(), title, body, currentTime, currentTime);
                string newContent = BuildFileContent(note);

                ReplaceForForeignFiles(filePath, newContent);
            }
        }

        private void ReplaceForForeignFiles(string filePath, string fileContent)
        {
            string tempFileName = $"{Guid.NewGuid()}.tmp";
            string tempFilePath = _fileSystem.CombinePath(_notesDirectory, tempFileName);

            try
            {
                _fileSystem.WriteAllText(tempFilePath, fileContent, Encoding.UTF8);
                _fileSystem.ReplaceFile(tempFilePath, filePath);
            }

            finally
            {
                TryDeleteTempFile(tempFilePath);
            }
        }

        private void TryDeleteTempFile(string tempFilePath)
        {
            try
            {
                if (_fileSystem.FileExists(tempFilePath))
                {
                    _fileSystem.DeleteFile(tempFilePath);
                }
            }
            catch (IOException) { }

            catch (UnauthorizedAccessException) { }
        }

        private string GetUniqueFileName(string baseName)
        {
            int counter = 1;
            string candidate = baseName;
            while (_fileSystem.FileExists(_fileSystem.CombinePath(_notesDirectory, candidate + ".md")))
            {
                candidate = $"{baseName} ({counter++})";
            }
            return candidate + ".md";
        }

        private string SanitizeName(string title)
        {
            foreach (char c in _fileSystem.GetInvalidFileNameChars())
            {
                title = title.Replace(c, '_');
            }
            return title;
        }

        private string? FindNoteFileById(Guid noteId)
        {
            foreach (string filePath in _fileSystem.GetFiles(_notesDirectory, "*.md"))
            {
                try
                {
                    string content = _fileSystem.ReadAllText(filePath);
                    var (note, _) = ParseFileContent(content);
                    if (note.Id == noteId)
                    {
                        return filePath;
                    }
                }
                catch { }
            }
            return null;
        }


    }
}
