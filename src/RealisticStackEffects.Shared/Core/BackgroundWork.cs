using System;
using System.Threading;

namespace RealisticStackEffects.Core
{
    /// <summary>
    /// A piece of the main thread's work done on another thread while the
    /// main thread goes on, and joined where its result is needed. One the
    /// pool has not begun by then runs on the caller's thread, so a busy pool
    /// only ever costs what the work did before. Made once and started again
    /// each time: a start allocates nothing but the pool's own small entry.
    /// Only one thread starts and joins it.
    /// </summary>
    public abstract class BackgroundWork
    {
        private const int Idle = 0;
        private const int Waiting = 1;
        private const int Running = 2;
        private const int Finished = 3;

        private static readonly WaitCallback FromPool = work => ((BackgroundWork)work).TakeFromPool();

        private int state;
        // Whether the pool still holds an entry for this work: one left by a
        // start that was joined before the pool came to it takes the next start's.
        private int entries;
        private Exception failure;

        /// <summary>The work itself: nothing in it may touch what the starting thread uses until it is joined.</summary>
        protected abstract void Run();

        /// <summary>Whether it was started and not yet joined.</summary>
        public bool Started => Volatile.Read(ref state) != Idle;

        /// <summary>Whether it was started and has finished: joining it now waits for nothing.</summary>
        public bool Ready => Volatile.Read(ref state) == Finished;

        /// <summary>Hands the work to the pool.</summary>
        public void Start()
        {
            if (Volatile.Read(ref state) != Idle)
                throw new InvalidOperationException("The work was started and not joined.");
            failure = null;
            Interlocked.Exchange(ref state, Waiting);
            if (Interlocked.CompareExchange(ref entries, 1, 0) == 0)
                ThreadPool.UnsafeQueueUserWorkItem(FromPool, this);
        }

        /// <summary>Does the work here if no thread has begun it; whether it did.</summary>
        public bool RunIfWaiting()
        {
            if (Interlocked.CompareExchange(ref state, Running, Waiting) != Waiting)
                return false;
            try
            {
                Run();
            }
            catch (Exception e)
            {
                failure = e;
            }
            finally
            {
                Volatile.Write(ref state, Finished);
            }
            return true;
        }

        /// <summary>
        /// Finishes the work, here if no thread has begun it, and leaves it
        /// ready to start again; what it threw, or null. Nothing to do when it
        /// was not started.
        /// </summary>
        public Exception Join()
        {
            if (Volatile.Read(ref state) == Idle)
                return null;
            Finish();
            var failed = failure;
            failure = null;
            Volatile.Write(ref state, Idle);
            return failed;
        }

        /// <summary>Has the work done, here if no thread has begun it, and still to be joined: for a look at what it left.</summary>
        public void Finish()
        {
            if (Volatile.Read(ref state) == Idle)
                return;
            RunIfWaiting();
            // The rest of a pass is a fraction of a millisecond: a wait on the
            // system's scheduler would often take longer.
            for (var spins = 1; Volatile.Read(ref state) != Finished; spins++)
            {
                if (spins % 16 == 0)
                    Thread.Sleep(0);
                else
                    Thread.SpinWait(40);
            }
        }

        private void TakeFromPool()
        {
            // Before looking for work: a start after this makes its own entry.
            Interlocked.Exchange(ref entries, 0);
            RunIfWaiting();
        }
    }
}
