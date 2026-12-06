using System;
using System.Linq;
using Snaptap;

internal static class EngineTests
{
    private const int A = 0x41, D = 0x44, W = 0x57, S = 0x53, X = 0x58;
    private static int _failed, _passed;

    private static SocdEngine New(SocdMode mode)
    {
        var e = new SocdEngine { Mode = mode };
        e.AddPair(A, D);
        e.AddPair(W, S);
        return e;
    }

    private static string Fmt(Decision d)
    {
        return (d.Block ? "block" : "pass") + "[" + string.Join(",", d.Inject.Select(a => a.ToString()).ToArray()) + "]";
    }

    private static void Expect(string name, Decision d, bool block, params KeyAction[] inject)
    {
        bool ok = d.Block == block && d.Inject.SequenceEqual(inject);
        if (ok) _passed++;
        else
        {
            _failed++;
            Console.WriteLine("FAIL " + name + ": got " + Fmt(d) + ", expected " +
                Fmt(new Decision(block, inject)));
        }
    }

    private static void True(string name, bool cond)
    {
        if (cond) _passed++;
        else { _failed++; Console.WriteLine("FAIL " + name); }
    }

    private static KeyAction Dn(int vk) { return new KeyAction(vk, true); }
    private static KeyAction Up(int vk) { return new KeyAction(vk, false); }

    private static int Main()
    {
        // ---- Last input wins (Snap Tap)
        var e = New(SocdMode.LastInput);
        Expect("A down passes", e.Process(A, true), false);
        Expect("A repeat passes", e.Process(A, true), false);
        Expect("D down swaps A->D", e.Process(D, true), true, Up(A), Dn(D));
        Expect("A repeat while D wins is swallowed", e.Process(A, true), true);
        Expect("D repeat passes", e.Process(D, true), false);
        Expect("D up restores A", e.Process(D, false), true, Up(D), Dn(A));
        Expect("A up passes", e.Process(A, false), false);
        True("all released", !e.IsLogicallyDown(A) && !e.IsLogicallyDown(D));

        Expect("A down", e.Process(A, true), false);
        Expect("D down", e.Process(D, true), true, Up(A), Dn(D));
        Expect("A (suppressed) up swallowed", e.Process(A, false), true);
        Expect("D up passes", e.Process(D, false), false);

        Expect("unmapped key passes", e.Process(X, true), false);
        Expect("pairs independent: A", e.Process(A, true), false);
        Expect("pairs independent: W", e.Process(W, true), false);
        Expect("S swaps only W", e.Process(S, true), true, Up(W), Dn(S));
        True("A untouched", e.IsLogicallyDown(A));

        // ---- Neutral
        e = New(SocdMode.Neutral);
        Expect("N: A down", e.Process(A, true), false);
        Expect("N: D cancels A", e.Process(D, true), true, Up(A));
        Expect("N: D repeat swallowed", e.Process(D, true), true);
        Expect("N: A up -> D pressed", e.Process(A, false), true, Dn(D));
        Expect("N: D up passes", e.Process(D, false), false);

        // ---- First input wins
        e = New(SocdMode.FirstInput);
        Expect("F: A down", e.Process(A, true), false);
        Expect("F: D ignored", e.Process(D, true), true);
        Expect("F: A up -> D pressed", e.Process(A, false), true, Up(A), Dn(D));
        Expect("F: D up", e.Process(D, false), false);

        // ---- Release / Sync
        e = New(SocdMode.LastInput);
        e.Process(A, true);
        e.Process(D, true); // game sees D only
        var rel = e.Release();
        True("release re-presses held A", rel.SequenceEqual(new[] { Dn(A) }));
        True("after release logical == physical", e.IsLogicallyDown(A) && e.IsLogicallyDown(D));

        e = New(SocdMode.LastInput);
        e.Sync(vk => vk == A);
        Expect("synced: D swaps held A", e.Process(D, true), true, Up(A), Dn(D));

        e = New(SocdMode.LastInput);
        Expect("key-up for untracked key passes", e.Process(A, false), false);

        True("duplicate key rejected", !New(SocdMode.LastInput).AddPair(A, X));
        True("self pair rejected", !new SocdEngine().AddPair(A, A));

        Console.WriteLine(_passed + " passed, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }
}
