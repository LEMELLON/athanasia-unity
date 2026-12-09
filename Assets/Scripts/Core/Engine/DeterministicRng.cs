using System;
using System.Collections.Generic;

namespace Athanasia.Core.Engine
{
    /// <summary>
    /// Deterministic Mulberry32 PRNG matching the reference TypeScript implementation bit-for-bit.
    /// </summary>
    public sealed class DeterministicRng
    {
        private int _state;

        public DeterministicRng(int seed)
        {
            _state = seed;
        }

        public int Seed => _state;

        /// <summary>
        /// Advances the Mulberry32 state and returns a double in [0, 1).
        /// </summary>
        public double NextDouble()
        {
            unchecked
            {
                _state = _state + 0x6d2b79f5;
                int s = _state;
                int t = (s ^ (int)((uint)s >> 15)) * (1 | s);
                t = (t + (t ^ (int)((uint)t >> 7)) * (61 | t)) ^ t;
                uint result = (uint)(t ^ (int)((uint)t >> 14));
                return result / 4294967296.0;
            }
        }

        /// <summary>
        /// Returns a deterministic integer in [0, max).
        /// </summary>
        public int NextInt(int max)
        {
            if (max <= 0) return 0;
            int value = (int)Math.Floor(NextDouble() * max);
            return value >= max ? max - 1 : value;
        }

        /// <summary>
        /// Returns a deterministic 1d6 die roll in [1, 6].
        /// </summary>
        public int NextDieRoll()
        {
            return NextInt(6) + 1;
        }

        /// <summary>
        /// Advances a seed using the same LCG step as gameEngine.ts (state.rngSeed * 1664525 + 1013904223) | 0.
        /// </summary>
        public static int AdvanceSeed(int currentSeed)
        {
            unchecked
            {
                return currentSeed * 1664525 + 1013904223;
            }
        }

        /// <summary>
        /// Returns a new Fisher-Yates shuffled list without mutating the input collection.
        /// </summary>
        public static List<T> Shuffle<T>(IList<T> items, DeterministicRng rng)
        {
            if (items == null) return new List<T>();
            var result = new List<T>(items);
            for (int i = result.Count - 1; i > 0; i--)
            {
                int j = rng.NextInt(i + 1);
                T temp = result[i];
                result[i] = result[j];
                result[j] = temp;
            }
            return result;
        }
    }
}
