using System;
using System.Collections.Generic;

namespace Snaptap
{
    /// <summary>How to resolve two opposing keys held at the same time.</summary>
    public enum SocdMode
    {
        /// <summary>Newest key wins; releasing it restores the older one (Snap Tap behaviour).</summary>
        LastInput,
        /// <summary>Both keys cancel out while held together.</summary>
        Neutral,
        /// <summary>The key pressed first keeps priority until released.</summary>
        FirstInput
    }

    public struct KeyAction
    {
        public readonly int Vk;
        public readonly bool Down;

        public KeyAction(int vk, bool down)
        {
            Vk = vk;
            Down = down;
        }

        public override string ToString()
        {
            return (Down ? "+" : "-") + Vk;
        }
    }

    /// <summary>
    /// Result of processing one physical key event.
    /// Block = swallow the original event. Inject = synthetic events to send instead (in order).
    /// </summary>
    public sealed class Decision
    {
        public static readonly Decision Pass = new Decision(false, new KeyAction[0]);
        public static readonly Decision Swallow = new Decision(true, new KeyAction[0]);

        public readonly bool Block;
        public readonly KeyAction[] Inject;

        public Decision(bool block, KeyAction[] inject)
        {
            Block = block;
            Inject = inject;
        }

        public static Decision Replace(params KeyAction[] inject)
        {
            return new Decision(true, inject);
        }
    }

    /// <summary>
    /// Pure SOCD logic, no Win32. Tracks what is physically held versus what the
    /// game has been told is held, and decides what to block or inject.
    /// </summary>
    public sealed class SocdEngine
    {
        private readonly Dictionary<int, int> _opposite = new Dictionary<int, int>();
        private readonly List<KeyValuePair<int, int>> _pairs = new List<KeyValuePair<int, int>>();
        private readonly bool[] _physical = new bool[256];
        private readonly bool[] _logical = new bool[256];

        public SocdMode Mode = SocdMode.LastInput;

        public IList<KeyValuePair<int, int>> Pairs
        {
            get { return _pairs.AsReadOnly(); }
        }

        public bool IsMapped(int vk)
        {
            return _opposite.ContainsKey(vk);
        }

        public bool IsPhysicallyDown(int vk)
        {
            return vk >= 0 && vk < 256 && _physical[vk];
        }

        public bool IsLogicallyDown(int vk)
        {
            return vk >= 0 && vk < 256 && _logical[vk];
        }

        public bool AddPair(int a, int b)
        {
            if (a == b || a <= 0 || b <= 0 || a > 255 || b > 255) return false;
            if (_opposite.ContainsKey(a) || _opposite.ContainsKey(b)) return false;
            _opposite[a] = b;
            _opposite[b] = a;
            _pairs.Add(new KeyValuePair<int, int>(a, b));
            return true;
        }

        public void ClearPairs()
        {
            _opposite.Clear();
            _pairs.Clear();
            Array.Clear(_physical, 0, 256);
            Array.Clear(_logical, 0, 256);
        }

        /// <summary>Seed state from the current keyboard (used when enabling).</summary>
        public void Sync(Func<int, bool> isDown)
        {
            foreach (int vk in _opposite.Keys)
            {
                bool d = isDown(vk);
                _physical[vk] = d;
                _logical[vk] = d;
            }
        }

        /// <summary>
        /// Make the game's view match the physical keyboard again (used when disabling
        /// or reconfiguring). Returns the events needed to get there.
        /// </summary>
        public KeyAction[] Release()
        {
            var actions = new List<KeyAction>();
            foreach (int vk in _opposite.Keys)
            {
                if (_physical[vk] != _logical[vk])
                {
                    actions.Add(new KeyAction(vk, _physical[vk]));
                    _logical[vk] = _physical[vk];
                }
            }
            return actions.ToArray();
        }

        public Decision Process(int vk, bool down)
        {
            int other;
            if (vk < 0 || vk > 255 || !_opposite.TryGetValue(vk, out other)) return Decision.Pass;
            return down ? KeyDown(vk, other) : KeyUp(vk, other);
        }

        private Decision KeyDown(int vk, int other)
        {
            // Auto-repeat: keep repeating only if the game currently sees this key held.
            if (_physical[vk])
                return _logical[vk] ? Decision.Pass : Decision.Swallow;

            _physical[vk] = true;

            switch (Mode)
            {
                case SocdMode.LastInput:
                    _logical[vk] = true;
                    if (_logical[other])
                    {
                        _logical[other] = false;
                        // Release the old direction before pressing the new one so the
                        // game never sees both at once.
                        return Decision.Replace(new KeyAction(other, false), new KeyAction(vk, true));
                    }
                    return Decision.Pass;

                case SocdMode.Neutral:
                    if (_physical[other])
                    {
                        _logical[vk] = false;
                        if (_logical[other])
                        {
                            _logical[other] = false;
                            return Decision.Replace(new KeyAction(other, false));
                        }
                        return Decision.Swallow;
                    }
                    _logical[vk] = true;
                    return Decision.Pass;

                default: // FirstInput
                    if (_logical[other])
                    {
                        _logical[vk] = false;
                        return Decision.Swallow;
                    }
                    _logical[vk] = true;
                    return Decision.Pass;
            }
        }

        private Decision KeyUp(int vk, int other)
        {
            if (!_physical[vk] && !_logical[vk])
                return Decision.Pass; // key was held before we started tracking

            _physical[vk] = false;
            bool wasSent = _logical[vk];
            _logical[vk] = false;

            bool restoreOther = _physical[other] && !_logical[other];
            if (restoreOther) _logical[other] = true;

            if (wasSent && !restoreOther) return Decision.Pass;
            if (!wasSent && !restoreOther) return Decision.Swallow;
            if (!wasSent) return Decision.Replace(new KeyAction(other, true));
            return Decision.Replace(new KeyAction(vk, false), new KeyAction(other, true));
        }
    }
}
