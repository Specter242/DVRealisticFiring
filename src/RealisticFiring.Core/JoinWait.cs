using System;

namespace RealisticFiring.Core
{
 public sealed class JoinWait
    {
        /// <summary>The longest a guest's loading waits, in s.</summary>
        public const double Seconds = 30.0;

        /// <summary>A hello is sent this often until the host answers, in s, and this many times at most.</summary>
        public const double HelloEvery = 3.0;
        public const int MostHellos = 10;

        /// <summary>
        /// The most one service counts, in s: the frame that loads a scene can
        /// take longer than the whole wait, with the host's answer already
        /// received and not yet read.
        /// </summary>
        public const double MostStep = 1.0;

        private double last;
        private double waited;
        private double nextHello;

        /// <summary>Whether the guest's loading waits.</summary>
        public bool Waiting { get; private set; }

        /// <summary>Whether a hello is still to be sent, now or later.</summary>
        public bool HelloPending { get; private set; }

        /// <summary>Hellos sent in this session.</summary>
        public int HellosSent { get; private set; }

        /// <summary>Whether anything is left to service.</summary>
        public bool Active => Waiting || HelloPending;

        /// <summary>A session joined at <paramref name="now"/> (s of a monotonic clock): a hello is due at once.</summary>
        public void Begin(double now)
        {
            last = now;
            waited = 0.0;
            nextHello = 0.0;
            HellosSent = 0;
            HelloPending = true;
            Waiting = false;
        }

        /// <summary>The guest's loading waits from here.</summary>
        public void Wait() => Waiting = true;

        /// <summary>The wait is over: the fittings came, or it was given up, or the session ended.</summary>
        public void StopWaiting() => Waiting = false;

        /// <summary>No more hellos: the host answered, or there is none to tell.</summary>
        public void StopHellos() => HelloPending = false;

        /// <summary>Counts the time to <paramref name="now"/>.</summary>
        public void Advance(double now)
        {
            var step = now - last;
            if (!(step > 0.0))
                return;
            last = now;
            waited += Math.Min(step, MostStep);
        }

        /// <summary>Whether the loading has waited long enough.</summary>
        public bool Overdue => Waiting && waited >= Seconds;

        /// <summary>Takes the hello now due, if one is: true once for each, and the next is <see cref="HelloEvery"/> later.</summary>
        public bool TakeHello()
        {
            if (!HelloPending)
                return false;
            if (HellosSent >= MostHellos)
            {
                HelloPending = false;
                return false;
            }
            if (HellosSent > 0 && waited < nextHello)
                return false;
            HellosSent++;
            nextHello = waited + HelloEvery;
            return true;
        }
    }
}
