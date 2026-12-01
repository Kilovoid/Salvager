using Salvager.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Text;
using CommunityToolkit.Mvvm.Input;
using System.Xml.Serialization;
using Salvager.Services;
using System.Linq;
using System.Threading.Tasks;
using MsBox.Avalonia;
using MsBox.Avalonia.Enums;
using System.IO;
using System.Net.Http.Headers;


namespace Salvager.ViewModels
{
    public partial class MainWindowViewModel : ObservableObject
    {
        private readonly INoteService _noteService;
        private readonly IDialogueService _dialogueService;
        private readonly IEditorViewModelFactory _editorFactory;
        private readonly Dictionary<Note, IEditorViewModel> _correspondingEditors;

        [ObservableProperty]
        private ObservableCollection<Note> _notes = new();

        [ObservableProperty]
        private bool _sortDescending = true;

        [ObservableProperty]
        private Note? _selectedNote;

        [ObservableProperty]
        private IEditorViewModel? _selectedNoteViewModel;

        public MainWindowViewModel(INoteService noteService, IDialogueService dialogueService,
            IEditorViewModelFactory editorFactory)
        {
            _correspondingEditors = new Dictionary<Note, IEditorViewModel>();
            _noteService = noteService;
            _dialogueService = dialogueService;
            _editorFactory = editorFactory;
            LoadNotesFromDisk();
        }

        private void LoadNotesFromDisk()
        {
            var loadedNotes = _noteService.LoadAll();
            _correspondingEditors.Clear();
            Notes.Clear();
            foreach (var note in loadedNotes)
            {
                Notes.Add(note);
            
            }
            SelectedNote = Notes.FirstOrDefault();
        }

        [RelayCommand]
        private async Task CreateNewNote()
        {
            var newNote = new Note("New Note", "");
            await CreateNoteAsync(newNote);
        }
        private async Task CreateNoteAsync(Note note)
        {
            if (string.IsNullOrWhiteSpace(note.Title))
            {
                await _dialogueService.ShowWarningAsync(
                    "Warning", "Check the title - it cannot be blank");
                return;
            }

            try
            {
                _noteService.SaveNote(note);
            }
            catch (Exception ex) when (
                ex is IOException || ex is UnauthorizedAccessException)
            {
                await _dialogueService.ShowErrorAsync(
                    "Error", $"Unable to create the note: {ex.Message}");
                return;
            }

            Notes.Add(note);
            SelectedNote = note;
        }

        [RelayCommand]
        private async Task SaveNote()
        {
            if (SelectedNote == null) return;
            try
            {
                _noteService.SaveNote(SelectedNote);
                SelectedNoteViewModel?.ResetSnapshot();
            }
            catch (ArgumentNullException ex)
            {
                await _dialogueService.ShowErrorAsync("Error", "Selected note is null");
                return;
            }
            catch (ArgumentException ex)
            {
                await _dialogueService.ShowErrorAsync("Error", $"Error in data : {ex.Message}");
                return;
            }
            catch (IOException ex)
            {
                await _dialogueService.ShowErrorAsync("Error",
                    $"Unable to save the note, please check the directory and disk :: {ex.Message}");
                return;
            }
            catch (Exception ex)
            {
                await _dialogueService.ShowErrorAsync("Error", $"Unknown Error, please restart the app!");
                return;
            }
        }
        [RelayCommand]
        private async Task DeleteNote()
        {
            if (SelectedNote == null) return;
            var noteToRemove = SelectedNote;

            ButtonResult result = await _dialogueService.ShowWarningAsync("Warning",
                "Are you sure you want to delete this note?",
                ButtonEnum.OkCancel);

            if (result == ButtonResult.Cancel)
            {
                return;
            }
            try
            {
                _noteService.DeleteNote(noteToRemove.Id);
                Notes.Remove(noteToRemove);
                _correspondingEditors.Remove(noteToRemove);

                SelectedNote = Notes.FirstOrDefault();
            }
            catch (ArgumentNullException ex)
            {
                await _dialogueService.ShowErrorAsync("Error", $"{ex.Message}");
                return;
            }
            catch (ArgumentException ex)
            {
                await _dialogueService.ShowErrorAsync("Error", $"{ex.Message}");
                return;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                await _dialogueService.ShowErrorAsync(
                    "Error", $"Unable to delete the note: {ex.Message}");
                return;
            }
        }

        [RelayCommand]
        private void DoSort()
        {
            var selected = SelectedNote;
            var sorted = SortDescending
                ? Notes.OrderByDescending(n => n.UpdatedAt).ToList()
                : Notes.OrderBy(n => n.UpdatedAt).ToList();
            for (int i =0; i < sorted.Count; i++)
            {
                var note = sorted[i];
                int currentIndex = Notes.IndexOf(note);
                if (currentIndex != i)
                {
                    Notes.Move(currentIndex, i);
                }
            }
            if (selected != null && Notes.Contains(selected))
            {
                SelectedNote = selected;
            }
        }

        [RelayCommand]
        private void Exit()
        {
            Environment.Exit(0);
        }

        partial void OnSelectedNoteChanged(Note value)
        {
            if (value == null)
            {
                SelectedNoteViewModel = null;
            }
            if (value != null)
            {
                if (!(_correspondingEditors.ContainsKey(value)))
                {
                    SelectedNoteViewModel = _editorFactory.Create(value);
                    var editor = SelectedNoteViewModel; //Запомнить на всякий случай
                    _correspondingEditors.Add(value, editor);
                }
                else
                {
                    SelectedNoteViewModel = _correspondingEditors[value];
                }

            }
        }
    }
}
