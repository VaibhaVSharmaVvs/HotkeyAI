using Thirdkey.Core.Dsl;

namespace Thirdkey.Core.Tests;

/// <summary>Which combinations earn a warning, and what is offered instead.</summary>
public sealed class CommonShortcutsTests
{
    [Theory]
    [InlineData(KeyName.C, "Copy")]
    [InlineData(KeyName.V, "Paste")]
    [InlineData(KeyName.X, "Cut")]
    [InlineData(KeyName.Z, "Undo")]
    [InlineData(KeyName.S, "Save")]
    [InlineData(KeyName.A, "Select all")]
    public void TheShortcutsEveryoneUsesAreNamed(KeyName key, string use) =>
        Assert.Equal(use, CommonShortcuts.NormalUse([KeyName.Ctrl, key]));

    [Fact]
    public void TheOrderKeysWerePressedInDoesNotHideOne() =>
        Assert.Equal("Copy", CommonShortcuts.NormalUse([KeyName.C, KeyName.Ctrl]));

    [Fact]
    public void ShiftAndALetterIsTyping()
    {
        // Shift+A binds without complaint and takes the capital A from every app.
        Assert.NotNull(CommonShortcuts.NormalUse([KeyName.Shift, KeyName.A]));
        Assert.Null(CommonShortcuts.NormalUse([KeyName.Shift, KeyName.F6]));
    }

    [Fact]
    public void OrdinaryHotkeysGetNoWarning()
    {
        Assert.Null(CommonShortcuts.NormalUse([KeyName.Ctrl, KeyName.Alt, KeyName.C]));
        Assert.Null(CommonShortcuts.NormalUse([KeyName.Ctrl, KeyName.Shift, KeyName.M]));
        Assert.Null(CommonShortcuts.NormalUse([KeyName.Win, KeyName.Shift, KeyName.C]));
    }

    [Theory]
    [InlineData]
    [InlineData(KeyName.C)]
    [InlineData(KeyName.Ctrl)]
    [InlineData(KeyName.Ctrl, KeyName.C, KeyName.V)]
    [InlineData(KeyName.Ctrl, KeyName.Alt, KeyName.Shift, KeyName.Esc)]
    public void ACombinationThatCannotBeBoundIsLeftToTheRuleThatSaysSo(params KeyName[] keys)
    {
        Assert.Null(CommonShortcuts.NormalUse(keys));
        Assert.Empty(CommonShortcuts.Alternatives(keys));
    }

    [Fact]
    public void AlternativesKeepTheKeyAndStartWithCtrlAlt() =>
        Assert.Equal(
            [KeyName.Ctrl, KeyName.Alt, KeyName.C],
            CommonShortcuts.Alternatives([KeyName.Ctrl, KeyName.C]).First());

    [Fact]
    public void NoAlternativeNeedsAWarningOrIsUnusable()
    {
        foreach (var key in Enum.GetValues<KeyName>().Where(k => !Keys.IsModifier(k)))
        {
            foreach (var offered in CommonShortcuts.Alternatives([KeyName.Ctrl, key]))
            {
                Assert.True(HotkeyChord.IsBindable(offered));
                Assert.Null(CommonShortcuts.NormalUse(offered));
                Assert.False(offered.SequenceEqual([KeyName.Ctrl, KeyName.Alt, KeyName.Delete]));
            }
        }
    }
}
