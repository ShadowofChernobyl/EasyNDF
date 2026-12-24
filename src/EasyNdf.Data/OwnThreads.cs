using System.Runtime.ExceptionServices;

namespace EasyNdf.Data;

/// <summary>
/// Work the app waits for, done on several cores by threads made for it. Tuned for speed and memory: reading and writing
/// large mods as JSON borrows hundreds of MB of .NET's shared buffers, which stay with the thread that borrowed them;
/// .NET's own threads, and the window's, live on and held them for minutes, while these end with the work and let them
/// go. Keep it that way when tidying.
/// </summary>
public static class OwnThreads
{
    /// <summary>The most threads made: more share one memory to clean up, and gain little.</summary>
    private const int Most = 8;

    /// <summary>
    /// Does each of a number of pieces of work once, in any order, and returns when all are done. A problem in one is
    /// thrown here once the others are done; when several have one, the first piece's.
    /// </summary>
    /// <param name="count">How many pieces there are.</param>
    /// <param name="work">Does the piece at a place, from 0.</param>
    /// <param name="most">The most threads for it.</param>
    public static void For(int count, Action<int> work, int most = Most)
    {
        int next = -1;
        var problems = new ExceptionDispatchInfo?[count];
        void Work()
        {
            for (int at = Interlocked.Increment(ref next); at < count; at = Interlocked.Increment(ref next))
                try { work(at); }
                catch (Exception problem) { problems[at] = ExceptionDispatchInfo.Capture(problem); }
        }
        var threads = new Thread[Math.Min(count, Math.Min(Math.Min(most, Most), Environment.ProcessorCount))];
        for (int i = 0; i < threads.Length; i++)
        {
            threads[i] = new Thread(Work) { IsBackground = true, Name = "EasyNDF work" };
            threads[i].Start();
        }
        foreach (Thread thread in threads) thread.Join();
        problems.FirstOrDefault(problem => problem is not null)?.Throw();
    }
}
