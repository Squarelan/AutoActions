using AutoActions.Profiles;
using AutoActions.Profiles.Actions;
using static AutoActions.RegressionTests.ProfileTests;

namespace AutoActions.RegressionTests;

internal static class ProfileAdderTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (var (list, _) in Events)
        {
            yield return ($"Profile.AdderRejectsUninsertedSelfReference.{list}", () =>
            {
                var profiles = NewProfiles("Owner");
                var (adder, candidate) = NewCandidate(profiles[0], list);
                candidate.ReferenceGuid = profiles[0].GUID;
                Check.False(adder.CanCreate, "Validate the candidate edge before it is added to the owner's list.");
                Check.Equal(0, profiles[0].GetProfileActions(list).Count);
            });
        }
        yield return ("Profile.AdderRejectsUninsertedIndirectCycle", () =>
        {
            var profiles = NewProfiles("A", "B", "C");
            Link(profiles[1], profiles[2], ProfileActionListType.Started);
            Link(profiles[2], profiles[0], ProfileActionListType.Started);
            var (adder, candidate) = NewCandidate(profiles[0], ProfileActionListType.Started);
            candidate.ReferenceGuid = profiles[1].GUID;
            Check.False(adder.CanCreate, "The stored B -> C -> A chain is valid until pending A -> B is included.");
            Check.Equal(0, profiles[0].ApplicationStarted.Count);
        });
        yield return ("Profile.AdderAcceptsUninsertedDagEdgeWithoutMutatingLists", () =>
        {
            var profiles = NewProfiles("A", "B", "C");
            Link(profiles[1], profiles[2], ProfileActionListType.Started);
            var (adder, candidate) = NewCandidate(profiles[0], ProfileActionListType.Started);
            candidate.ReferenceGuid = profiles[1].GUID;
            Check.True(adder.CanCreate);
            Check.Equal(0, profiles[0].ApplicationStarted.Count);
            Check.Equal(1, profiles[1].ApplicationStarted.Count);
        });
        yield return ("Profile.AdderAllowsBackReferenceInDifferentEvent", () =>
        {
            var profiles = NewProfiles("A", "B");
            Link(profiles[1], profiles[0], ProfileActionListType.Closed);
            var (adder, candidate) = NewCandidate(profiles[0], ProfileActionListType.Started);
            candidate.ReferenceGuid = profiles[1].GUID;
            Check.True(adder.CanCreate, "Started and Closed are separate execution graphs.");
            Check.Equal(0, profiles[0].ApplicationStarted.Count);
        });
        yield return ("Profile.AdderRevalidatesWhenCandidateTargetChanges", () =>
        {
            var profiles = NewProfiles("A", "B");
            var (adder, candidate) = NewCandidate(profiles[0], ProfileActionListType.Started);
            candidate.ReferenceGuid = profiles[0].GUID;
            Check.False(adder.CanCreate);
            candidate.ReferenceGuid = profiles[1].GUID;
            Check.True(adder.CanCreate);
            candidate.ReferenceGuid = profiles[0].GUID;
            Check.False(adder.CanCreate);
            Check.Equal(0, profiles[0].ApplicationStarted.Count);
        });
        yield return ("Profile.AdderRejectsMissingCandidateTarget", () =>
        {
            var profiles = NewProfiles("A");
            var (adder, candidate) = NewCandidate(profiles[0], ProfileActionListType.Started);
            Check.False(adder.CanCreate);
            candidate.ReferenceGuid = Guid.NewGuid();
            Check.False(adder.CanCreate);
            Check.Equal(0, profiles[0].ApplicationStarted.Count);
        });
        yield return ("Profile.AdderCannotSubmitUninsertedSelfReference", () =>
        {
            var profiles = NewProfiles("A");
            var (adder, candidate) = NewCandidate(profiles[0], ProfileActionListType.Started);
            candidate.ReferenceGuid = profiles[0].GUID;
            bool accepted = false;
            adder.OKClicked += (_, _) => accepted = true;
            adder.CreateBaseProfileAction(null!);
            Check.False(accepted, "An invalid candidate must not reach the insertion callback.");
            Check.Equal(0, profiles[0].ApplicationStarted.Count);
        });
    }

    private static (ProfileActionAdder Adder, ReferenceProfileAction Candidate) NewCandidate(
        Profile owner, ProfileActionListType list)
    {
        // Keep phase-one tests compilable against the legacy API; exercise the real contextual overload once added.
        var constructor = typeof(ProfileActionAdder).GetConstructor([typeof(Profile), typeof(ProfileActionListType)]);
        var adder = constructor is null
            ? new ProfileActionAdder()
            : (ProfileActionAdder)constructor.Invoke([owner, list]);
        adder.ActionType = adder.ProfileActions.Single(type => type.ActionType == typeof(ReferenceProfileAction));
        return (adder, (ReferenceProfileAction)adder.ProfileAction);
    }
}
