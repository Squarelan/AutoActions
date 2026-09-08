using AutoActions.Profiles;
using AutoActions.Profiles.Actions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AutoActions.RegressionTests;

internal static class ProfileTests
{
    internal static readonly (ProfileActionListType List, ApplicationChangedType Change)[] Events =
    [
        (ProfileActionListType.Started, ApplicationChangedType.Started),
        (ProfileActionListType.Closed, ApplicationChangedType.Closed),
        (ProfileActionListType.GotFocus, ApplicationChangedType.GotFocus),
        (ProfileActionListType.LostFocus, ApplicationChangedType.LostFocus)
    ];

    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (var (list, _) in Events)
        {
            yield return ($"Profile.CanSaveRejectsDirectCycle.{list}", () =>
            {
                var profiles = NewProfiles("A");
                var action = Link(profiles[0], profiles[0], list);
                Check.False(action.CanSave, "A reference to its own event chain must be rejected.");
            });
            yield return ($"Profile.CanSaveRejectsIndirectCycle.{list}", () =>
            {
                var profiles = NewProfiles("A", "B", "C");
                var action = Link(profiles[0], profiles[1], list);
                Link(profiles[1], profiles[2], list);
                Link(profiles[2], profiles[0], list);
                Check.False(action.CanSave, "A -> B -> C -> A must return false, not overflow.");
            });
            yield return ($"Profile.CanSaveRejectsMissingDescendant.{list}", () =>
            {
                var profiles = NewProfiles("A", "B");
                var action = Link(profiles[0], profiles[1], list);
                profiles[1].GetProfileActions(list).Add(new ReferenceProfileAction { ReferenceGuid = Guid.NewGuid() });
                Check.False(action.CanSave, "A dangling descendant must be rejected without throwing.");
            });
            yield return ($"Profile.CanSaveAcceptsDiamondDag.{list}", () =>
            {
                var profiles = Diamond(list);
                Check.True(Reference(profiles[0]).CanSave, "A shared descendant is a DAG, not a cycle.");
                Check.Equal(2, profiles[0].GetProfileActions(list).Count);
                Check.Equal(1, profiles[1].GetProfileActions(list).Count);
                Check.Equal(1, profiles[2].GetProfileActions(list).Count);
                Check.Equal(0, profiles[3].GetProfileActions(list).Count);
            });
        }

        yield return ("Profile.CanSaveRejectsMissingTarget", () =>
        {
            NewProfiles("A");
            Check.False(new ReferenceProfileAction().CanSave);
            Check.False(new ReferenceProfileAction { ReferenceGuid = Guid.NewGuid() }.CanSave);
        });
        yield return ("Profile.BackReferencesInDifferentEventsAreNotCycles", () =>
        {
            var profiles = NewProfiles("A", "B");
            var started = Link(profiles[0], profiles[1], ProfileActionListType.Started);
            var closed = Link(profiles[1], profiles[0], ProfileActionListType.Closed);
            Check.True(started.CanSave);
            Check.True(closed.CanSave);
            Check.True(Reference(profiles[0]).RunAction(ApplicationChangedType.Started).Success);
            Check.True(Reference(profiles[1]).RunAction(ApplicationChangedType.Closed).Success);
        });
        yield return ("Profile.GetChildActionsIncludesCurrentAndNestedReferences", () =>
        {
            var profiles = NewProfiles("A", "B", "C");
            var first = Link(profiles[0], profiles[1], ProfileActionListType.Started);
            var second = Link(profiles[1], profiles[2], ProfileActionListType.Started);
            var children = first.GetChildActions(first, ProfileActionListType.Started);
            Check.Equal(2, children.Count);
            Check.True(children.Contains(first));
            Check.True(children.Contains(second));
        });
        yield return ("Profile.GetChildActionsTerminatesOnCycle", () =>
        {
            var profiles = NewProfiles("A", "B");
            var first = Link(profiles[0], profiles[1], ProfileActionListType.Started);
            var second = Link(profiles[1], profiles[0], ProfileActionListType.Started);
            var children = first.GetChildActions(first, ProfileActionListType.Started);
            Check.Equal(2, children.Count);
            Check.True(children.Contains(first));
            Check.True(children.Contains(second));
        });
        yield return ("Profile.ReferenceGuidJsonRoundTrip", () =>
        {
            var profiles = NewProfiles("A");
            var action = Reference(profiles[0]);
            var payload = JObject.Parse(JsonConvert.SerializeObject(action));
            Check.Equal(1, payload.Count, "The stored reference must remain a GUID, not an object graph.");
            Check.Equal(profiles[0].GUID, payload[nameof(ReferenceProfileAction.ReferenceGuid)]!.ToObject<Guid>());
            var restored = payload.ToObject<ReferenceProfileAction>()!;
            Check.Equal(action.ReferenceGuid, restored.ReferenceGuid);
            Check.True(ReferenceEquals(profiles[0], restored.ReferenceProfile));
            Check.True(restored.CanSave);
        });
    }

    internal static Profile[] NewProfiles(params string[] names)
    {
        Globals.Instance.Settings = new UserAppSettings();
        var profiles = names.Select(name => new Profile { Name = name }).ToArray();
        foreach (var profile in profiles)
            Globals.Instance.Settings.ApplicationProfiles.Add(profile);
        return profiles;
    }

    internal static ReferenceProfileAction Reference(Profile target) => new() { ReferenceGuid = target.GUID };

    internal static ReferenceProfileAction Link(Profile owner, Profile target, ProfileActionListType list)
    {
        var action = Reference(target);
        owner.GetProfileActions(list).Add(action);
        return action;
    }

    internal static Profile[] Diamond(ProfileActionListType list)
    {
        var profiles = NewProfiles("A", "B", "C", "D");
        Link(profiles[0], profiles[1], list);
        Link(profiles[0], profiles[2], list);
        Link(profiles[1], profiles[3], list);
        Link(profiles[2], profiles[3], list);
        return profiles;
    }
}
