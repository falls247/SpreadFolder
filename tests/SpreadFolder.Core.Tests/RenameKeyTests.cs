using SpreadFolder.Core.Input;

namespace SpreadFolder.Core.Tests;

public class RenameKeyTests
{
    [Theory]
    [InlineData(1, true, RenameKeyTarget.Items)]          // the selection comes first, also in a registered group
    [InlineData(3, false, RenameKeyTarget.Items)]
    [InlineData(0, true, RenameKeyTarget.RegisteredPane)] // nothing selected: the group's name
    [InlineData(0, false, RenameKeyTarget.None)]
    public void Decide_PrefersTheSelection_ThenTheRegisteredGroup(int selected, bool registered, RenameKeyTarget expected)
    {
        Assert.Equal(expected, RenameKey.Decide(selected, registered));
    }
}
