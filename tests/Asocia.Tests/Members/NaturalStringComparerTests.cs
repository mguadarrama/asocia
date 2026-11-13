using Asocia.Core.Members;

namespace Asocia.Tests.Members;

// Orden natural: las secuencias de dígitos se comparan como números
// («2/1» va antes que «10/1») y los nulos van al final.
public sealed class NaturalStringComparerTests
{
    [Fact]
    public void Compare_DigitSequences_AsNumbers()
    {
        Assert.True(NaturalStringComparer.Instance.Compare("2/1", "10/1") < 0);
        Assert.True(NaturalStringComparer.Instance.Compare("10/1", "2/1") > 0);
        Assert.Equal(0, NaturalStringComparer.Instance.Compare("10/1", "10/1"));
    }

    [Fact]
    public void Sort_Aliases_NaturalOrder()
    {
        var aliases = new List<string> { "10/1", "2/1", "1/1", "20/3" };

        aliases.Sort(NaturalStringComparer.Instance);

        Assert.Equal(["1/1", "2/1", "10/1", "20/3"], aliases);
    }

    [Fact]
    public void Compare_NullsLast()
    {
        Assert.True(NaturalStringComparer.Instance.Compare(null, "2/1") > 0);
        Assert.True(NaturalStringComparer.Instance.Compare("2/1", null) < 0);
        Assert.Equal(0, NaturalStringComparer.Instance.Compare(null, null));
    }

    [Fact]
    public void Compare_SameNumber_FewerLeadingZerosFirst()
    {
        Assert.True(NaturalStringComparer.Instance.Compare("2", "002") < 0);
    }

    [Fact]
    public void Compare_Text_Ordinal()
    {
        Assert.True(NaturalStringComparer.Instance.Compare("a", "b") < 0);
        Assert.Equal(0, NaturalStringComparer.Instance.Compare("Parella", "Parella"));
    }
}
