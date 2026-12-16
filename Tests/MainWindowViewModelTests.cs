using System;
using System.Collections.Generic;
using System.Text;
using Moq;
using MsBox.Avalonia.Enums;
using Salvager.Models;
using Salvager.Services;
using Salvager.ViewModels;

namespace Tests
{
    public class MainWindowViewModelTests
    {
        private readonly Mock<INoteService> _mockService;

        private readonly MainWindowViewModel _viewModel;

        private readonly Mock<IDialogueService> _mockDialogueService;

        private readonly Mock<IEditorViewModelFactory> _mockEditorFactory;

        private readonly Mock<IEditorViewModel> _mockEditor;

        public MainWindowViewModelTests()
        {
            _mockService = new Mock<INoteService>();
            _mockDialogueService = new Mock<IDialogueService>();
            _mockEditorFactory = new Mock<IEditorViewModelFactory>();
            _mockEditor = new Mock<IEditorViewModel>();
            _mockService.Setup(s => s
            .LoadAll()).Returns(new List<Note>());
            _mockEditorFactory.Setup(factory => factory
            .Create(It.IsAny<Note>())).Returns(_mockEditor.Object);
            _viewModel = new MainWindowViewModel(_mockService.Object, _mockDialogueService.Object,
                _mockEditorFactory.Object);
        }

        [Fact]
        public void Constructor_LoadsNotesFromDisk()
        {
            var note1 = new Note(Guid.NewGuid(), "Note 1", "", DateTime.Now, DateTime.Now);
            var note2 = new Note(Guid.NewGuid(), "Note 2", "", DateTime.Now, DateTime.Now);
            var expectedNoteList = new List<Note> { note1, note2 };

            _mockService.Setup(s => s
            .LoadAll()).Returns(expectedNoteList);
            _mockService.Invocations.Clear();
            _mockEditorFactory.Setup(f => f
            .Create(It.IsAny<Note>())).Returns<Note>(note => new EditorViewModel(note));

            var viewModel = new MainWindowViewModel(_mockService.Object, _mockDialogueService.Object,
                _mockEditorFactory.Object);

            Assert.Equal(2, viewModel.Notes.Count);
            Assert.Equal(note1.Id, viewModel.Notes[0].Id);
            Assert.Equal(note1.Title, viewModel.Notes[0].Title);
            Assert.Equal(note1.Id, viewModel.SelectedNote.Id);
            Assert.NotNull(viewModel.SelectedNote);
            Assert.NotNull(viewModel.SelectedNoteViewModel);
            Assert.Equal(note1.Id, viewModel.SelectedNoteViewModel.CurrentPage.Id);

            _mockService.Verify(s => s
            .LoadAll(), Times.Once);
        }

        [Fact]
        public void Constructor_NoNotes_StillLoadsEmptyList()
        {
            _mockService.Setup(s => s
            .LoadAll()).Returns([]);
            _mockService.Invocations.Clear();

            var viewModel = new MainWindowViewModel(_mockService.Object, _mockDialogueService.Object,
                _mockEditorFactory.Object);

            Assert.Empty(viewModel.Notes);
            Assert.Null(viewModel.SelectedNote);
            Assert.Null(viewModel.SelectedNoteViewModel);

            _mockService.Verify(s => s
            .LoadAll(), Times.Once);
        }

        [Fact]
        public async Task CreateNewNote_Works()
        {
            await _viewModel.CreateNewNoteCommand.ExecuteAsync(null);

            Assert.Single(_viewModel.Notes);
            Assert.Equal("New Note", _viewModel.Notes[0].Title);
            Assert.Equal(_viewModel.Notes[0], _viewModel.SelectedNote);
            Assert.NotNull(_viewModel.SelectedNoteViewModel);
            _mockService.Verify(s => s
            .SaveNote(It.IsAny<Note>()), Times.Once);
        }

        [Fact]
        public async Task CreateNewNote_WhenSavingFails_KeepsCurrentNote()
        {
            var currentNote = new Note("Existing Note", "Content");

            _viewModel.Notes.Add(currentNote);
            _viewModel.SelectedNote = currentNote;

            var currentEditor = _viewModel.SelectedNoteViewModel;
            var expectedError = new IOException("Unable to save");

            _mockService.Setup(s => s
                .SaveNote(It.IsAny<Note>()))
                .Throws(expectedError);

            _mockDialogueService.Setup(dialogue => dialogue
                .ShowErrorAsync(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            await _viewModel.CreateNewNoteCommand.ExecuteAsync(null);

            Assert.Same(currentNote, Assert.Single(_viewModel.Notes));
            Assert.Same(currentNote, _viewModel.SelectedNote);
            Assert.Same(currentEditor, _viewModel.SelectedNoteViewModel);

            _mockDialogueService.Verify(dialogue => dialogue
                .ShowErrorAsync(It.IsAny<string>(), It.IsAny<string>()),
                Times.Once);
        }

        [Fact]
        public async Task SaveNote_SelectedNoteIsNull_Returns()
        {
            _mockService.Setup(s => s
            .LoadAll()).Returns(new List<Note>());

            _viewModel.SelectedNote = null;

            await _viewModel.SaveNoteCommand.ExecuteAsync(null);

            _mockService.Verify(s => s
            .SaveNote(It.IsAny<Note>()), Times.Never);
        }

        [Fact]
        public async Task SaveNote_Works()
        {
            var note = new Note(Guid.NewGuid(), "Test Note", "", DateTime.Now, DateTime.Now);

            _mockService.Setup(s => s
            .LoadAll()).Returns([note]);

            _viewModel.SelectedNote = note;

            await _viewModel.SaveNoteCommand.ExecuteAsync(null);

            _mockService.Verify(s => s
            .SaveNote(It.IsAny<Note>()), Times.Once);
            _mockEditor.Verify(f => f
            .ResetSnapshot(), Times.Once);
        }

        [Theory]
        [InlineData(typeof(ArgumentNullException))]
        [InlineData(typeof(ArgumentException))]
        [InlineData(typeof(IOException))]
        [InlineData(typeof(Exception))]
        public async Task SaveNote_Error_CallsMessageBox(Type exception)
        {
            var note = new Note(Guid.NewGuid(), "Test Note", "", DateTime.Now, DateTime.Now);

            //_mockService.Setup(s => s
            //.LoadAll()).Returns([note]);
            _viewModel.Notes.Add(note);
            _viewModel.SelectedNote = note;
            var expectedException = (Exception)Activator.CreateInstance(exception);
            _mockService.Setup(s => s
            .SaveNote(note)).Throws(expectedException);
            await _viewModel.SaveNoteCommand.ExecuteAsync(null);

            _mockService.Verify(s => s
            .SaveNote(It.IsAny<Note>()), Times.Once);
            _mockDialogueService.Verify(dial => dial
            .ShowErrorAsync(It.IsAny<string>(),
            It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task DeleteNote_SelectedNoteNull_Returns()
        {
            _mockService.Setup(s => s
            .LoadAll()).Returns(new List<Note>());

            _viewModel.SelectedNote = null;

            await _viewModel.DeleteNoteCommand.ExecuteAsync(null);

            _mockService.Verify(s => s
            .DeleteNote(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task DeleteNote_OnCancelPressed_Returns()
        {
            var note = new Note(Guid.NewGuid(), "Test Note", "", DateTime.Now, DateTime.Now);
            _viewModel.Notes.Add(note);
            _viewModel.SelectedNote = note;

            _mockDialogueService.Setup(dial => dial
            .ShowWarningAsync("Warning",
            "Are you sure you want to delete this note?",
            ButtonEnum.OkCancel)).ReturnsAsync(ButtonResult.Cancel);

            await _viewModel.DeleteNoteCommand.ExecuteAsync(null);

            _mockService.Verify(s => s
            .DeleteNote(It.IsAny<Guid>()), Times.Never);
            Assert.NotEmpty(_viewModel.Notes);
            Assert.NotNull(_viewModel.SelectedNote);
            Assert.NotNull(_viewModel.SelectedNoteViewModel);
        }

        [Fact]
        public async Task DeleteNote_WhenDeletingFails_KeepsCurrentNote()
        {
            var currentNote = new Note(
                Guid.NewGuid(), "Existing Note", "Content",
                DateTime.Now, DateTime.Now);

            _viewModel.Notes.Add(currentNote);
            _viewModel.SelectedNote = currentNote;

            var currentEditor = _viewModel.SelectedNoteViewModel;
            var expectedError = new IOException("Unable to delete");

            _mockDialogueService.Setup(dialogue => dialogue
                .ShowWarningAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    ButtonEnum.OkCancel))
                .ReturnsAsync(ButtonResult.Ok);

            _mockService.Setup(service => service
                .DeleteNote(currentNote.Id))
                .Throws(expectedError);

            _mockDialogueService.Setup(dialogue => dialogue
                .ShowErrorAsync(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            await _viewModel.DeleteNoteCommand.ExecuteAsync(null);

            Assert.Same(currentNote, Assert.Single(_viewModel.Notes));
            Assert.Same(currentNote, _viewModel.SelectedNote);
            Assert.Same(currentEditor, _viewModel.SelectedNoteViewModel);

            _mockDialogueService.Verify(dialogue => dialogue
                .ShowErrorAsync(It.IsAny<string>(), It.IsAny<string>()),
                Times.Once);
        }

        [Fact]
        public async Task DeleteNote_OnOkPressed_Works()
        {
            var note = new Note(Guid.NewGuid(), "Test Note", "", DateTime.Now, DateTime.Now);
            _viewModel.Notes.Add(note);
            _viewModel.SelectedNote = note;

            _mockDialogueService.Setup(dial => dial
            .ShowWarningAsync("Warning",
            "Are you sure you want to delete this note?",
            ButtonEnum.OkCancel)).ReturnsAsync(ButtonResult.Ok);

            await _viewModel.DeleteNoteCommand.ExecuteAsync(null);

            _mockService.Verify(s => s
            .DeleteNote(It.IsAny<Guid>()), Times.Once);
            Assert.Empty(_viewModel.Notes);
            Assert.Null(_viewModel.SelectedNote);
            Assert.Null(_viewModel.SelectedNoteViewModel);
        }

        [Theory]
        [InlineData(typeof(ArgumentNullException))]
        [InlineData(typeof(ArgumentException))]
        public async Task DeleteNote_Error_CallsMessageBox(Type exception)
        {
            Guid testGuid = Guid.NewGuid();
            var note = new Note(testGuid, "Test Note", "", DateTime.Now, DateTime.Now);

            //_mockService.Setup(s => s
            //.LoadAll()).Returns([note]);
            _viewModel.Notes.Add(note);
            _viewModel.SelectedNote = note;
            var expectedException = (Exception)Activator.CreateInstance(exception);
            _mockService.Setup(s => s
            .DeleteNote(testGuid)).Throws(expectedException);
            await _viewModel.DeleteNoteCommand.ExecuteAsync(null);

            _mockService.Verify(s => s
            .DeleteNote(It.IsAny<Guid>()), Times.Once);
            _mockDialogueService.Verify(dial => dial
            .ShowErrorAsync(It.IsAny<string>(),
            It.IsAny<string>()), Times.Once);
            Assert.NotNull(_viewModel.SelectedNote);
            Assert.NotNull(_viewModel.SelectedNoteViewModel);
            Assert.NotEmpty(_viewModel.Notes);
        }

        [Fact]
        public void DoSort_Works()
        {
            DateTime note1DateTime = new DateTime(12, 12, 12, 12, 12, 12);
            var note1 = new Note(Guid.NewGuid(), "Test Note 1", "", note1DateTime, note1DateTime);
            var note2 = new Note(Guid.NewGuid(), "Test Note 2", "", DateTime.Now, DateTime.Now);

            _viewModel.Notes.Add(note1);
            _viewModel.Notes.Add(note2);
            _viewModel.SelectedNote = note1;

            var expectedNotes = new List<Note> { note2, note1 };

            _viewModel.DoSortCommand.Execute(null);

            Assert.Equal(expectedNotes, _viewModel.Notes);
            Assert.Equal(note2, _viewModel.Notes[0]);
            Assert.Equal(note1, _viewModel.Notes[1]);
            Assert.Equal(note1, _viewModel.SelectedNote);
            Assert.Equal(2, _viewModel.Notes.Count);
            _mockService.Verify(s => s
            .SaveNote(It.IsAny<Note>()), Times.Never);
        }

        [Fact]
        public void DoSort_FalseSortDescending_SortsAscending()
        {
            DateTime note1DateTime = new DateTime(12, 12, 12, 12, 12, 12);
            var note1 = new Note(Guid.NewGuid(), "Test Note 1", "", note1DateTime, note1DateTime);
            var note2 = new Note(Guid.NewGuid(), "Test Note 2", "", DateTime.Now, DateTime.Now);

            _viewModel.Notes.Add(note1);
            _viewModel.Notes.Add(note2);
            _viewModel.SelectedNote = note1;
            _viewModel.SortDescending = false;
            var expectedNotes = new List<Note> { note1, note2 };

            _viewModel.DoSortCommand.Execute(null);

            Assert.Equal(expectedNotes, _viewModel.Notes);
            Assert.Equal(note1, _viewModel.Notes[0]);
            Assert.Equal(note2, _viewModel.Notes[1]);
            Assert.Equal(note1, _viewModel.SelectedNote);
            Assert.Equal(2, _viewModel.Notes.Count);
            _mockService.Verify(s => s
            .SaveNote(It.IsAny<Note>()), Times.Never);
        }

        [Fact]
        public void LoadedNote_SwitchingBack_KeepsEditorAndUnsavedChanges()
        {
            var note1 = new Note("Title1", "Content1");
            var note2 = new Note("Title2", "Content2");

            _mockService
                .Setup(service => service.LoadAll())
                .Returns(new List<Note> { note1, note2 });

            _mockEditorFactory
                .Setup(factory => factory.Create(It.IsAny<Note>()))
                .Returns<Note>(note => new EditorViewModel(note));

            var viewModel = new MainWindowViewModel(
                _mockService.Object,
                _mockDialogueService.Object,
                _mockEditorFactory.Object);

            var originalEditor = viewModel.SelectedNoteViewModel;

            Assert.Same(note1, viewModel.SelectedNote);
            Assert.NotNull(originalEditor);

            note1.Content = "Unsaved content";

            viewModel.SelectedNote = note2;
            viewModel.SelectedNote = note1;

            Assert.Same(originalEditor, viewModel.SelectedNoteViewModel);
            Assert.Equal("Unsaved content", note1.Content);
            Assert.True(note1.IsDirty);
        }

        [Fact]
        public async Task DeleteNote_KeepsRemainingEditorAndUnsavedChanges()
        {
            var note1 = new Note("Title1", "Content1");
            var note2 = new Note("Title2", "Content2");

            _mockEditorFactory
                .Setup(factory => factory.Create(It.IsAny<Note>()))
                .Returns<Note>(note => new EditorViewModel(note));

            _viewModel.Notes.Add(note1);
            _viewModel.Notes.Add(note2);

            _viewModel.SelectedNote = note1;
            var originalEditor = _viewModel.SelectedNoteViewModel;

            Assert.NotNull(originalEditor);

            note1.Content = "Unsaved content";
            _viewModel.SelectedNote = note2;

            _mockDialogueService
                .Setup(dialogue => dialogue.ShowWarningAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    ButtonEnum.OkCancel))
                .ReturnsAsync(ButtonResult.Ok);

            await _viewModel.DeleteNoteCommand.ExecuteAsync(null);

            Assert.Single(_viewModel.Notes);
            Assert.Same(note1, _viewModel.SelectedNote);
            Assert.Same(originalEditor, _viewModel.SelectedNoteViewModel);
            Assert.Equal("Unsaved content", note1.Content);
            Assert.True(note1.IsDirty);
        }
    }
}
