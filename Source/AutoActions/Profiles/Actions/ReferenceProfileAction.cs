using AutoActions.ProjectResources;
using CodectoryCore.UI.Wpf;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AutoActions.Profiles.Actions
{
    [JsonObject(MemberSerialization.OptIn)]
    public class ReferenceProfileAction : ProfileActionBase
    {
        private static readonly ProfileActionListType[] EventLists =
        {
            ProfileActionListType.Started, ProfileActionListType.Closed,
            ProfileActionListType.GotFocus, ProfileActionListType.LostFocus
        };

        [ThreadStatic]
        private static HashSet<(Guid Profile, ApplicationChangedType Event)> _runningProfiles;

        public override bool CanSave => IsLoopFree();
        public override string CannotSaveMessage => CanSave ? string.Empty : ProjectLocales.MessageReferenceLoop;
        public DispatchingObservableCollection<Profile> AllProfiles => Globals.Instance?.Settings?.ApplicationProfiles;
        public override string ActionTypeName => ProjectLocales.ReferenceProfileAction;

        private Guid _referenceGuid = Guid.Empty;

        [JsonProperty]
        public Guid ReferenceGuid { get => _referenceGuid; set { _referenceGuid = value; OnPropertyChanged(); OnPropertyChanged(nameof(ReferenceProfile)); OnPropertyChanged(nameof(CanSave)); } }

        public Profile ReferenceProfile
        {
            get => ReferenceGuid == Guid.Empty ? null : AllProfiles?.FirstOrDefault(p => p != null && p.GUID == ReferenceGuid);
            set => ReferenceGuid = value?.GUID ?? Guid.Empty;
        }

        public override string ActionDescription => ReferenceProfile?.Name
            ?? string.Format(ProjectLocales.MessageReferenceProfileNotFound, ReferenceGuid);

        public ReferenceProfileAction() : base() { }

        public override ActionEndResult RunAction(ApplicationChangedType changedType)
            => RunAction(changedType, CancellationToken.None);

        public override ActionEndResult RunAction(ApplicationChangedType changedType, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var profile = ReferenceProfile;
            if (profile == null)
                return Failure(string.Format(ProjectLocales.MessageReferenceProfileNotFound, ReferenceGuid));

            var path = _runningProfiles ??= new HashSet<(Guid, ApplicationChangedType)>();
            var key = (profile.GUID, changedType);
            if (!path.Add(key))
                return Failure(ProjectLocales.MessageReferenceLoop);

            try
            {
                var listType = changedType switch
                {
                    ApplicationChangedType.Started => ProfileActionListType.Started,
                    ApplicationChangedType.Closed => ProfileActionListType.Closed,
                    ApplicationChangedType.GotFocus => ProfileActionListType.GotFocus,
                    ApplicationChangedType.LostFocus => ProfileActionListType.LostFocus,
                    _ => ProfileActionListType.None
                };
                foreach (var action in profile.GetProfileActions(listType).ToArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (action == null)
                        return Failure("Profile contains a missing action.");
                    EventHandler<CodectoryCore.Logging.LogEntry> relay = (_, entry) => CallNewLog(entry);
                    action.NewLog += relay;
                    ActionEndResult result;
                    try
                    {
                        result = action is ProfileActionBase cancellable
                            ? cancellable.RunAction(changedType, cancellationToken)
                            : action.RunAction(changedType);
                    }
                    finally
                    {
                        action.NewLog -= relay;
                    }
                    cancellationToken.ThrowIfCancellationRequested();
                    if (result == null || !result.Success)
                        return result ?? Failure(action.GetType().Name + " failed.");
                }
                return new ActionEndResult(true);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return Failure(ex.Message, ex);
            }
            finally
            {
                path.Remove(key);
                if (path.Count == 0)
                    _runningProfiles = null;
            }
        }

        private ActionEndResult Failure(string message, Exception exception = null)
        {
            CallNewLog(new CodectoryCore.Logging.LogEntry(
                exception == null ? message : $"{message}\r\n{exception.StackTrace}", CodectoryCore.Logging.LogEntryType.Error));
            return new ActionEndResult(false, message, exception);
        }

        public bool IsLoopFree() => IsLoopFree(null, ProfileActionListType.None);

        internal bool IsLoopFree(Profile owner, ProfileActionListType ownerList)
        {
            var profiles = AllProfiles?.ToList();
            var target = ReferenceProfile;
            if (profiles == null || target == null)
                return false;

            if (owner != null && ownerList != ProfileActionListType.None)
            {
                return Visit(owner, ownerList, new HashSet<Guid>(), new HashSet<Guid>(), owner, this);
            }

            bool foundInAnyList = false;
            foreach (var listType in EventLists)
            {
                foreach (var profile in profiles)
                {
                    var actions = profile?.GetProfileActions(listType);
                    if (actions != null && actions.Contains(this))
                    {
                        foundInAnyList = true;
                        if (!Visit(profile, listType, new HashSet<Guid>(), new HashSet<Guid>()))
                            return false;
                    }
                }
            }

            if (foundInAnyList)
                return true;

            foreach (var listType in EventLists)
            {
                if (!Visit(target, listType, new HashSet<Guid>(), new HashSet<Guid>()))
                    return false;
            }
            return true;
        }

        internal static bool IsEventLoopFree(Profile profile, ProfileActionListType listType)
            => Visit(profile, listType, new HashSet<Guid>(), new HashSet<Guid>());

        private static bool Visit(Profile profile, ProfileActionListType listType,
            HashSet<Guid> path, HashSet<Guid> completed, Profile owner = null, ReferenceProfileAction candidate = null)
        {
            if (profile == null)
                return false;
            if (completed.Contains(profile.GUID))
                return true;
            if (!path.Add(profile.GUID))
                return false;
            var actions = profile.GetProfileActions(listType);
            if (actions == null)
                return false;
            foreach (var action in actions)
            {
                if (action == null)
                    return false;
                if (action is ReferenceProfileAction reference && !Visit(reference.ReferenceProfile, listType, path, completed, owner, candidate))
                    return false;
            }
            if (owner != null && profile.GUID == owner.GUID && candidate != null && !actions.Contains(candidate)
                && !Visit(candidate.ReferenceProfile, listType, path, completed, owner, candidate))
                return false;
            path.Remove(profile.GUID);
            completed.Add(profile.GUID);
            return true;
        }

        public List<ReferenceProfileAction> GetChildActions(ReferenceProfileAction action, ProfileActionListType listType)
        {
            var actions = new List<ReferenceProfileAction>();
            if (action == null)
                return actions;
            var visited = new HashSet<ReferenceProfileAction>();
            var pending = new Stack<ReferenceProfileAction>();
            pending.Push(action);
            while (pending.TryPop(out var current))
            {
                if (!visited.Add(current))
                    continue;
                actions.Add(current);
                var children = current.ReferenceProfile?.GetProfileActions(listType);
                if (children != null)
                    foreach (var child in children.OfType<ReferenceProfileAction>().Reverse())
                        pending.Push(child);
            }
            return actions;
        }
    }

    public class ProfileChainInfo
    {
        public Profile Profile { get; }
        public bool HasParent { get; set; }
        public List<ReferenceProfileAction> ApplicationStartedChilds = new List<ReferenceProfileAction>();
        public List<ReferenceProfileAction> ApplicationClosedChilds = new List<ReferenceProfileAction>();
        public List<ReferenceProfileAction> ApplicationGotFocusChilds = new List<ReferenceProfileAction>();
        public List<ReferenceProfileAction> ApplicationLostFocusChilds = new List<ReferenceProfileAction>();

        public List<ReferenceProfileAction> AllActions => ApplicationStartedChilds.Concat(ApplicationClosedChilds)
            .Concat(ApplicationGotFocusChilds).Concat(ApplicationLostFocusChilds).ToList();

        public bool ApplicationStartedChildsHaveLoop => !ReferenceProfileAction.IsEventLoopFree(Profile, ProfileActionListType.Started);
        public bool ApplicationClosedChildsHaveLoop => !ReferenceProfileAction.IsEventLoopFree(Profile, ProfileActionListType.Closed);
        public bool ApplicationGotFocusChildsHaveLoop => !ReferenceProfileAction.IsEventLoopFree(Profile, ProfileActionListType.GotFocus);
        public bool ApplicationLostFocusChildsHaveLoop => !ReferenceProfileAction.IsEventLoopFree(Profile, ProfileActionListType.LostFocus);
        public bool HasLoop => ApplicationStartedChildsHaveLoop || ApplicationClosedChildsHaveLoop
            || ApplicationGotFocusChildsHaveLoop || ApplicationLostFocusChildsHaveLoop;

        public ProfileChainInfo(Profile profile)
        {
            Profile = profile;
        }
    }
}
