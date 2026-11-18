using ContextIndex.Core.Security;

namespace ContextIndex.UnitTests.Security;

public sealed class SafeErrorsTests
{
    private static Exception Capture(Action action)
    {
        try { action(); }
        catch (Exception ex) { return ex; }
        throw new InvalidOperationException("No exception.");
    }

    [Fact]
    public void Framework_exception_messages_are_replaced_by_a_generic_message()
    {
        var framework = Capture(() => Enumerable.Empty<int>().First());
        Assert.IsType<InvalidOperationException>(framework);
        Assert.False(SafeErrors.IsUserFacing(framework));
        Assert.Equal(SafeErrors.GenericMessage, SafeErrors.MessageFor(framework));
        Assert.False(SafeErrors.IsUserFacing(Capture(() => int.Parse("x", System.Globalization.CultureInfo.InvariantCulture))));
        Assert.False(SafeErrors.IsUserFacing(new NullReferenceException("secret")));
    }

    [Fact]
    public void Domain_exception_messages_are_shown()
    {
        Assert.True(SafeErrors.IsUserFacing(new NotFoundException("Project 'x' was not found.")));
        Assert.True(SafeErrors.IsUserFacing(new AccessDeniedException("No.")));
        Assert.Equal("No.", SafeErrors.MessageFor(new AccessDeniedException("No.")));
    }
}
