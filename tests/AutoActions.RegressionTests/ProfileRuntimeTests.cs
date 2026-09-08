using AutoActions.Profiles;
using AutoActions.Profiles.Actions;
using static AutoActions.RegressionTests.ProfileTests;

namespace AutoActions.RegressionTests;

internal static class ProfileRuntimeTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        foreach (var (list, change) in Events)
        {
            yield return ($"Profile.RuntimeDiamondExecutesSharedLeafForEachBranch.{list}", () =>
            {
                var profiles = Diamond(list);
                var leaf = new ProbeAction();
                var unrelated = new ProbeAction(_ => new ActionEndResult(false));
                profiles[3].GetProfileActions(list).Add(leaf);
                foreach (var (other, _) in Events.Where(item => item.List != list))
                    profiles[3].GetProfileActions(other).Add(unrelated);
                Check.True(Reference(profiles[0]).RunAction(change).Success);
                Check.Equal(2, leaf.Seen.Count, "Each branch must run the shared leaf; visited is not global.");
                Check.True(leaf.Seen.All(seen => seen == change), "The original event must reach every leaf.");
                Check.Equal(0, unrelated.Seen.Count, "Other event lists must not execute.");
            });
            yield return ($"Profile.RuntimePropagatesNestedFailure.{list}", () =>
            {
                var profiles = NewProfiles("A", "B", "C");
                Link(profiles[0], profiles[1], list);
                Link(profiles[1], profiles[2], list);
                var error = new InvalidOperationException("leaf failed");
                var leaf = new ProbeAction(_ => new ActionEndResult(false, error.Message, error));
                profiles[2].GetProfileActions(list).Add(leaf);
                var result = Reference(profiles[0]).RunAction(change);
                Check.Equal(1, leaf.Seen.Count);
                Check.False(result.Success, "Ancestor references must not turn a child failure into success.");
                Check.Equal(error.Message, result.ErrorInfo);
                Check.True(ReferenceEquals(error, result.ErrorObject), "Preserve the original error object.");
            });
        }

        yield return ("Profile.RuntimeRejectsDirectCycle", () =>
        {
            var profiles = NewProfiles("A");
            var action = Link(profiles[0], profiles[0], ProfileActionListType.Started);
            Check.False(action.RunAction(ApplicationChangedType.Started).Success);
        });
        yield return ("Profile.RuntimeRejectsIndirectCycle", () =>
        {
            var profiles = NewProfiles("A", "B", "C");
            var action = Link(profiles[0], profiles[1], ProfileActionListType.Closed);
            Link(profiles[1], profiles[2], ProfileActionListType.Closed);
            Link(profiles[2], profiles[0], ProfileActionListType.Closed);
            Check.False(action.RunAction(ApplicationChangedType.Closed).Success);
        });
        yield return ("Profile.RuntimeRejectsMissingTargetAndDescendant", () =>
        {
            var profiles = NewProfiles("A", "B");
            var missing = new ReferenceProfileAction { ReferenceGuid = Guid.NewGuid() };
            Check.False(missing.RunAction(ApplicationChangedType.GotFocus).Success);
            Link(profiles[0], profiles[1], ProfileActionListType.GotFocus);
            profiles[1].ApplicationGotFocus.Add(missing);
            Check.False(Reference(profiles[0]).RunAction(ApplicationChangedType.GotFocus).Success);
        });
        yield return ("Profile.RuntimeClearsPathAfterReturnedFailure", () => VerifyPathCleanup(false));
        yield return ("Profile.RuntimeClearsPathAfterThrownException", () => VerifyPathCleanup(true));
    }

    private static void VerifyPathCleanup(bool throws)
    {
        var profiles = NewProfiles("A", "B");
        Link(profiles[0], profiles[1], ProfileActionListType.LostFocus);
        var error = new InvalidOperationException("first invocation fails");
        int attempts = 0;
        var leaf = new ProbeAction(_ =>
        {
            if (++attempts > 1)
                return new ActionEndResult(true);
            if (throws)
                throw error;
            return new ActionEndResult(false, error.Message, error);
        });
        profiles[1].ApplicationLostFocus.Add(leaf);
        var action = Reference(profiles[0]);
        var failure = action.RunAction(ApplicationChangedType.LostFocus);
        Check.False(failure.Success);
        Check.Equal(error.Message, failure.ErrorInfo);
        Check.True(ReferenceEquals(error, failure.ErrorObject));
        Check.True(action.RunAction(ApplicationChangedType.LostFocus).Success, "A finished call must release its path guard.");
        Check.Equal(2, attempts);
    }

    private sealed class ProbeAction(Func<ApplicationChangedType, ActionEndResult>? run = null) : ProfileActionBase
    {
        public List<ApplicationChangedType> Seen { get; } = [];
        public override string ActionDescription => "In-memory regression leaf";
        public override string ActionTypeName => "Regression leaf";
        public override bool CanSave => true;
        public override string CannotSaveMessage => string.Empty;

        public override ActionEndResult RunAction(ApplicationChangedType changedType)
        {
            Seen.Add(changedType);
            return run?.Invoke(changedType) ?? new ActionEndResult(true);
        }
    }
}
