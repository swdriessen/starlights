using AwesomeAssertions;
using Moq;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class CapabilityCompositionEditTests
{
    private static readonly CharacterContentBinding _binding = new("test", "1.0.0", "root");

    [TestMethod]
    public void AppliesAndReconcilesOneCandidateBeforeAssignment()
    {
        var before = Mock.Of<ICharacterComposition>();
        var candidate = Mock.Of<ICharacterComposition>();
        var completed = Mock.Of<ICharacterComposition>();
        var rules = Rules();
        rules.SetupGet(value => value.RequiresCompositionReconciliation).Returns(true);
        var character = Character.Create(Guid.NewGuid(), "test", new CharacterBuild(rules.Object, _binding, before));
        var edit = Edit(candidate);
        var reconciler = Reconciler(completed);

        character.ApplyCompositionEdit(rules.Object, edit.Object, "command", TestEditAcceptance.Candidate, reconciler.Object);

        character.Build!.Composition.Should().BeSameAs(completed);
        edit.Verify(value => value.Apply(before, "command"), Times.Once);
        reconciler.Verify(value => value.Reconcile(before, candidate,
            It.Is<CompositionEditContext>(context =>
                context.Kind == CompositionEditKind.CapabilityEdit && context.SelectionId == null
                && context.Acceptance == TestEditAcceptance.Candidate)), Times.Once);
        rules.Verify(value => value.Validate(completed), Times.Once);
        character.IsPreparedFor(TestEditAcceptance.Candidate).Should().BeTrue();
    }

    [TestMethod]
    public void MismatchedPinOrReconcilerNeverAppliesCandidate()
    {
        var before = Mock.Of<ICharacterComposition>();
        var rules = Rules();
        var character = Character.Create(Guid.NewGuid(), "test", new CharacterBuild(rules.Object, _binding, before));
        var originalBuild = character.Build;
        var edit = Edit(Mock.Of<ICharacterComposition>());
        var reconciler = Reconciler(Mock.Of<ICharacterComposition>());
        edit.SetupGet(value => value.Content).Returns(new CharacterContentBinding("test", "2.0.0", "root"));

        Action wrongEdit = () => character.ApplyCompositionEdit(rules.Object, edit.Object, "command", TestEditAcceptance.Candidate, reconciler.Object);
        wrongEdit.Should().Throw<InvalidOperationException>();
        edit.SetupGet(value => value.Content).Returns(_binding);
        reconciler.SetupGet(value => value.RulesetId).Returns("OTHER");
        Action wrongReconciler = () => character.ApplyCompositionEdit(rules.Object, edit.Object, "command", TestEditAcceptance.Candidate, reconciler.Object);
        wrongReconciler.Should().Throw<InvalidOperationException>();
        reconciler.SetupGet(value => value.RulesetId).Returns("TEST");
        rules.SetupGet(value => value.Content).Returns(new CharacterContentBinding("test", "2.0.0", "root"));
        Action wrongRules = () => character.ApplyCompositionEdit(rules.Object, edit.Object, "command", TestEditAcceptance.Candidate, reconciler.Object);
        wrongRules.Should().Throw<InvalidOperationException>();
        rules.SetupGet(value => value.Content).Returns(_binding);
        rules.SetupGet(value => value.Id).Returns("OTHER");
        Action wrongRulesetIdentity = () => character.ApplyCompositionEdit(rules.Object, edit.Object, "command", TestEditAcceptance.Candidate, reconciler.Object);
        wrongRulesetIdentity.Should().Throw<InvalidOperationException>();
        edit.Verify(value => value.Apply(It.IsAny<ICharacterComposition>(), It.IsAny<string>()), Times.Never);
        character.Build.Should().BeSameAs(originalBuild);
    }

    [TestMethod]
    public void RequiredReconciliation_RejectsMissingOrMismatchedProviderBeforeMutation()
    {
        var before = Mock.Of<ICharacterComposition>();
        var rules = Rules();
        rules.SetupGet(value => value.RequiresCompositionReconciliation).Returns(true);
        var character = Character.Create(Guid.NewGuid(), "test", new CharacterBuild(rules.Object, _binding, before));
        var reconciler = Reconciler(Mock.Of<ICharacterComposition>());
        reconciler.SetupGet(value => value.Content).Returns(new CharacterContentBinding("test", "2.0.0", "root"));

        Action missing = () => character.RecordChoice(rules.Object, "selection", ["answer"], TestEditAcceptance.Candidate);
        Action mismatched = () => character.RecordChoice(rules.Object, "selection", ["answer"],
            TestEditAcceptance.Candidate, reconciler.Object);

        missing.Should().Throw<InvalidOperationException>();
        mismatched.Should().Throw<InvalidOperationException>();
        rules.Verify(value => value.RecordChoice(It.IsAny<ICharacterComposition>(), It.IsAny<string>(),
            It.IsAny<IReadOnlyList<string>>()), Times.Never);
        character.Build!.Composition.Should().BeSameAs(before);
        character.IsPreparedFor(TestEditAcceptance.Candidate).Should().BeFalse();
    }

    [TestMethod]
    public void FailedApplicationReconciliationOrFinalValidationLeavesOriginalBuild()
    {
        var before = Mock.Of<ICharacterComposition>();
        var candidate = Mock.Of<ICharacterComposition>();
        var completed = Mock.Of<ICharacterComposition>();
        var rules = Rules();
        var character = Character.Create(Guid.NewGuid(), "test", new CharacterBuild(rules.Object, _binding, before));
        var originalBuild = character.Build;
        var edit = Edit(candidate);
        var reconciler = Reconciler(completed);
        edit.Setup(value => value.Apply(before, "command")).Throws<InvalidOperationException>();

        Action apply = () => character.ApplyCompositionEdit(rules.Object, edit.Object, "command", TestEditAcceptance.Candidate, reconciler.Object);
        apply.Should().Throw<InvalidOperationException>();
        character.Build.Should().BeSameAs(originalBuild);
        character.IsPreparedFor(TestEditAcceptance.Candidate).Should().BeFalse();
        edit.Setup(value => value.Apply(before, "command")).Returns(candidate);
        reconciler.Setup(value => value.Reconcile(before, candidate, It.IsAny<CompositionEditContext>()))
            .Throws<InvalidOperationException>();
        apply.Should().Throw<InvalidOperationException>();
        character.Build.Should().BeSameAs(originalBuild);
        character.IsPreparedFor(TestEditAcceptance.Candidate).Should().BeFalse();
        reconciler.Setup(value => value.Reconcile(before, candidate, It.IsAny<CompositionEditContext>()))
            .Returns(completed);
        rules.Setup(value => value.Validate(completed)).Throws<InvalidOperationException>();
        apply.Should().Throw<InvalidOperationException>();
        character.Build.Should().BeSameAs(originalBuild);
        character.IsPreparedFor(TestEditAcceptance.Candidate).Should().BeFalse();
    }

    [TestMethod]
    public void PreparedCharacter_RejectsAnotherCandidateBeforeMutation()
    {
        // arrange
        var before = Mock.Of<ICharacterComposition>();
        var rules = Rules();
        var character = Character.Create(Guid.NewGuid(), "test", new CharacterBuild(rules.Object, _binding, before));
        var edit = Edit(Mock.Of<ICharacterComposition>());
        var reconciler = Reconciler(Mock.Of<ICharacterComposition>());
        var first = EditAcceptanceCandidate.Create(Guid.NewGuid(), 4);
        var other = EditAcceptanceCandidate.Create(Guid.NewGuid(), 4);
        var otherRevision = EditAcceptanceCandidate.Create(first.OperationId, 5);
        character.EnsureNavigation("concept", first);

        // act
        Action apply = () => character.ApplyCompositionEdit(rules.Object, edit.Object, "command", otherRevision, reconciler.Object);
        Action rename = () => character.Rename("different", other);

        // assert
        apply.Should().Throw<InvalidOperationException>();
        rename.Should().Throw<InvalidOperationException>();
        edit.Verify(value => value.Apply(It.IsAny<ICharacterComposition>(), It.IsAny<string>()), Times.Never);
        character.Build!.Composition.Should().BeSameAs(before);
        character.Name.Should().Be("test");
        character.IsPreparedFor(first).Should().BeTrue();
        character.IsPreparedFor(other).Should().BeFalse();
        character.IsPreparedFor(otherRevision).Should().BeFalse();
    }

    [TestMethod]
    public void InitializeNavigation_IsRestrictedToNewUnpreparedCharacters()
    {
        // arrange
        var before = Mock.Of<ICharacterComposition>();
        var rules = Rules();
        var build = new CharacterBuild(rules.Object, _binding, before);
        var owner = Guid.NewGuid();
        var created = Character.Create(owner, "new", build);
        var reconstituted = Character.Reconstitute(created.Id, owner, "saved", build);
        var prepared = Character.Create(owner, "prepared", build);
        prepared.EnsureNavigation("concept", TestEditAcceptance.Candidate);

        // act
        created.InitializeNavigation("concept");
        Action repeat = () => created.InitializeNavigation("concept");
        Action saved = () => reconstituted.InitializeNavigation("concept");
        Action edit = () => prepared.InitializeNavigation("concept");

        // assert
        created.Navigation.Should().NotBeNull();
        repeat.Should().Throw<InvalidOperationException>();
        saved.Should().Throw<InvalidOperationException>();
        edit.Should().Throw<InvalidOperationException>();
    }

    private static Mock<ICharacterBuildRules> Rules()
    {
        var rules = new Mock<ICharacterBuildRules>();
        rules.SetupGet(value => value.Id).Returns("TEST");
        rules.SetupGet(value => value.RulesetId).Returns("TEST");
        rules.SetupGet(value => value.Content).Returns(_binding);
        return rules;
    }

    private static Mock<ICharacterCompositionEdit<string>> Edit(ICharacterComposition candidate)
    {
        var edit = new Mock<ICharacterCompositionEdit<string>>();
        edit.SetupGet(value => value.RulesetId).Returns("TEST");
        edit.SetupGet(value => value.Content).Returns(_binding);
        edit.Setup(value => value.Apply(It.IsAny<ICharacterComposition>(), It.IsAny<string>())).Returns(candidate);
        return edit;
    }

    private static Mock<ICharacterCompositionReconciler> Reconciler(ICharacterComposition completed)
    {
        var reconciler = new Mock<ICharacterCompositionReconciler>();
        reconciler.SetupGet(value => value.RulesetId).Returns("TEST");
        reconciler.SetupGet(value => value.Content).Returns(_binding);
        reconciler.Setup(value => value.Reconcile(
            It.IsAny<ICharacterComposition>(), It.IsAny<ICharacterComposition>(), It.IsAny<CompositionEditContext>()))
            .Returns(completed);
        return reconciler;
    }
}
