using CodectoryCore.UI.Wpf;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.Windows;
using AutoActions.UWP;
using AutoActions.ProjectResources;

namespace AutoActions.Profiles.Actions
{
    public class ProfileActionAdder : DialogViewModelBase
    {


        private readonly Profile _owner;
        private readonly ProfileActionListType _ownerList;

        private bool _editMode = false;
        private bool _canCreate = false;

        public bool CanCreate { get => _canCreate; set { _canCreate = value; OnPropertyChanged(); } }
        public bool EditMode { get => _editMode; set { _editMode = value; OnPropertyChanged(); } }


        private ActionTypeDescription _actionType = null;

        public ActionTypeDescription ActionType

        {
            get { return _actionType; }
            set 
            {
                _actionType = value;
                ContentControlViewModel = _actionType == null ? null : (BaseViewModel)Activator.CreateInstance(_actionType.ActionType);
                OnPropertyChanged(); 
            }
        }

        private void ContentControlViewModel_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            UpdateCanCreate();
        }

        private BaseViewModel _contentControlViewModel;
        public BaseViewModel ContentControlViewModel
        {
            get { return _contentControlViewModel; }
            set
            {
                if (_contentControlViewModel != null)
                    _contentControlViewModel.PropertyChanged -= ContentControlViewModel_PropertyChanged;
                _contentControlViewModel = value;
                if (_contentControlViewModel != null)
                    _contentControlViewModel.PropertyChanged += ContentControlViewModel_PropertyChanged;
                ProfileAction = (IProfileAction)ContentControlViewModel;
                OnPropertyChanged();

            }
        }
    

        private IProfileAction _profileAction = null;

        public IProfileAction ProfileAction { get => _profileAction; set { _profileAction = value; OnPropertyChanged(); UpdateCanCreate(); } }

        public List<ActionTypeDescription> ProfileActions
        {
            get
            {
                return new List<ActionTypeDescription>() { 
                    new ActionTypeDescription(typeof(DisplayAction), ProjectLocales.DisplayAction), 
                    new ActionTypeDescription(typeof(RunProgramAction), ProjectLocales.RunProgramAction),
                    new ActionTypeDescription(typeof(CloseProgramAction), ProjectLocales.CloseProgramAction),
                    new ActionTypeDescription(typeof(ReferenceProfileAction), ProjectLocales.ReferenceProfileAction),
                    new ActionTypeDescription(typeof(AudioDeviceAction), ProjectLocales.AudioAction) };
            }
        }


        public RelayCommand<object> OKClickCommand { get; private set; }

        public event EventHandler OKClicked;

        public ProfileActionAdder() : this(null, ProfileActionListType.None) { }

        public ProfileActionAdder(Profile owner, ProfileActionListType listType)
        {
            _owner = owner;
            _ownerList = listType;
            EditMode = false;
            Title = ProjectLocales.Add;
            CreateRelayCommands();
        }

        public ProfileActionAdder(IProfileAction action) : this(null, ProfileActionListType.None, action) { }

        public ProfileActionAdder(Profile owner, ProfileActionListType listType, IProfileAction action) : this(owner, listType)
        {
            EditMode = true;
            ActionType = ProfileActions.First(d => d.ActionType.Equals(action.GetType()));
            ContentControlViewModel = (BaseViewModel)action;
            Title = ProjectLocales.Edit;
        }

        private void CreateRelayCommands()
        {
            OKClickCommand = new RelayCommand<object>(CreateBaseProfileAction);
        }



        private void UpdateCanCreate()
        {
            CanCreate = ActionType != null && ProfileAction != null
                && (ProfileAction is ReferenceProfileAction reference
                    ? reference.IsLoopFree(_owner, _ownerList)
                    : ProfileAction.CanSave);
        }




        public void DetachListeners()
        {
            if (_contentControlViewModel != null)
                _contentControlViewModel.PropertyChanged -= ContentControlViewModel_PropertyChanged;
        }

        public void CreateBaseProfileAction(object parameter)
        {
            UpdateCanCreate();
            if (!CanCreate)
                return;
            DetachListeners();
            OKClicked?.Invoke(this, EventArgs.Empty);
            CloseDialog(parameter as Window);
        }
     

    }
}
