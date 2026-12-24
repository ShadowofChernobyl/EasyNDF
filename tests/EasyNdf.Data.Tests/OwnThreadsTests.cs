namespace EasyNdf.Data.Tests;

/// <summary>Work shared out over threads of its own is all done, once each, and a problem in it reaches the caller.</summary>
public class OwnThreadsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1000)]
    public void Every_piece_is_done_once(int count)
    {
        var done = new int[count];
        OwnThreads.For(count, at => Interlocked.Increment(ref done[at]));
        Assert.All(done, times => Assert.Equal(1, times));
    }

    [Fact]
    public void The_first_piece_with_a_problem_is_told_and_the_others_are_done()
    {
        var done = new int[50];
        InvalidDataException told = Assert.Throws<InvalidDataException>(() => OwnThreads.For(50, at =>
        {
            Interlocked.Increment(ref done[at]);
            if (at is 7 or 31) throw new InvalidDataException("piece " + at);
        }));
        Assert.Equal("piece 7", told.Message);
        Assert.Equal(50, done.Sum());
    }
}
