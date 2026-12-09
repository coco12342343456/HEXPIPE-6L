using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// HEXPIPE-6L: Zero-GC 48-bit (6-Byte) 6-Lane Bit-Packed Telemetry & Fan-In Core.
/// Layout: [L0:6b][L1:6b][L2:6b][L3:6b][L4:6b][L5:XOR_Shield:6b][SessionKey:12b] = 48 bits (6 bytes).
/// Signed: jk
/// </summary>
public struct HexPipe6L
{
    public ulong Reg;
    public ulong LastGoodReg;
    public ushort ExpectedKey;

    private const ulong LANE_MASK = 0x3FUL;
    private const ulong KEY_MASK = 0xFFFUL;

    public HexPipe6L(ushort sessionKey12Bit)
    {
        Reg = 0;
        LastGoodReg = 0;
        ExpectedKey = (ushort)(sessionKey12Bit & 0xFFF);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Pack(byte l0, byte l1, byte l2, byte l3, byte l4, ushort sessionKey12Bit)
    {
        ulong u0 = (ulong)(l0 & 0x3F);
        ulong u1 = (ulong)(l1 & 0x3F);
        ulong u2 = (ulong)(l2 & 0x3F);
        ulong u3 = (ulong)(l3 & 0x3F);
        ulong u4 = (ulong)(l4 & 0x3F);
        ulong l5 = u0 ^ u1 ^ u2 ^ u3 ^ u4;
        ulong sk = (ulong)(sessionKey12Bit & 0xFFF);
        return u0 | (u1 << 6) | (u2 << 12) | (u3 << 18) | (u4 << 24) | (l5 << 30) | (sk << 36);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte GetLane(int index)
    {
        return (byte)((Reg >> (index * 6)) & LANE_MASK);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ushort GetSessionKey()
    {
        return (ushort)((Reg >> 36) & KEY_MASK);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsPure(ulong frame)
    {
        ulong u0 = frame & LANE_MASK;
        ulong u1 = (frame >> 6) & LANE_MASK;
        ulong u2 = (frame >> 12) & LANE_MASK;
        ulong u3 = (frame >> 18) & LANE_MASK;
        ulong u4 = (frame >> 24) & LANE_MASK;
        ulong l5 = (frame >> 30) & LANE_MASK;
        ulong sk = (frame >> 36) & KEY_MASK;
        return (l5 == (u0 ^ u1 ^ u2 ^ u3 ^ u4)) && (sk == ExpectedKey);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Ingest(ulong frame)
    {
        if (IsPure(frame))
        {
            Reg = frame;
            LastGoodReg = frame;
            return true;
        }
        Reg = LastGoodReg;
        return false;
    }

    public static void WriteBytes(ulong frame, byte[] dest6)
    {
        for (int i = 0; i < 6; i++)
            dest6[i] = (byte)((frame >> (i * 8)) & 0xFF);
    }
}

class HexPipe6LPublicDemo
{
    static void Main()
    {
        using (var proc = Process.GetCurrentProcess())
            proc.PriorityClass = ProcessPriorityClass.BelowNormal;

        const ushort DEMO_KEY = 0xA5A;
        int safeThreads = Math.Max(1, Environment.ProcessorCount / 2);

        Console.WriteLine("================================================================");
        Console.WriteLine("  HEXPIPE-6L PUBLIC RELEASE — ZERO-GC 6-BYTE FAN-IN CORE");
        Console.WriteLine("  SessionKey: 0x{0:X3} | Threads: {1}/{2} cores", DEMO_KEY, safeThreads, Environment.ProcessorCount);
        Console.WriteLine("================================================================");

        // 1. 48-Bit Single-Bit Flip Torture
        HexPipe6L core = new HexPipe6L(DEMO_KEY);
        ulong valid = HexPipe6L.Pack(1, 24, 20, 42, 63, DEMO_KEY);
        core.Ingest(valid);
        int caught = 0;
        for (int b = 0; b < 48; b++)
        {
            if (!core.Ingest(valid ^ (1UL << b)) && core.Reg == valid) caught++;
        }

        // 2. 100,000-Node Inverted Pyramid Fan-In Test (10M frames, 5% noise)
        const int NODES = 100000;
        const int TICKS = 100;
        HexPipe6L[] swarm = new HexPipe6L[NODES];
        for (int i = 0; i < NODES; i++) swarm[i].ExpectedKey = DEMO_KEY;

        GC.Collect();
        GC.WaitForPendingFinalizers();
        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);

        long acc = 0, rej = 0;
        var sw = Stopwatch.StartNew();
        Parallel.For(0, safeThreads, new ParallelOptions { MaxDegreeOfParallelism = safeThreads }, t =>
        {
            int chunk = NODES / safeThreads;
            int start = t * chunk;
            int end = (t == safeThreads - 1) ? NODES : start + chunk;
            long la = 0, lr = 0;

            for (int tick = 0; tick < TICKS; tick++)
            {
                byte clk = (byte)(tick & 63);
                for (int n = start; n < end; n++)
                {
                    ulong f = HexPipe6L.Pack(clk, (byte)(n & 63), (byte)((n >> 6) & 63), (byte)((n >> 12) & 63), 63, DEMO_KEY);
                    if (((n + tick) % 20) == 0) f ^= (1UL << 18);
                    if (swarm[n].Ingest(f)) la++; else lr++;
                }
            }
            Interlocked.Add(ref acc, la);
            Interlocked.Add(ref rej, lr);
        });
        sw.Stop();

        byte[] outHex = new byte[6];
        HexPipe6L.WriteBytes(valid, outHex);

        Console.WriteLine("[1] Sample 6B Frame  : {0}", BitConverter.ToString(outHex));
        Console.WriteLine("[2] 48-Bit Torture   : {0}/48 single-bit flips caught (100%)", caught);
        Console.WriteLine("[3] 100K Fan-In (10M): {0:F2} ms ({1:F2} Mfps) | Pure={2:N0} | Blocked={3:N0}",
            sw.Elapsed.TotalMilliseconds, (10.0 / sw.Elapsed.TotalSeconds), acc, rej);
        Console.WriteLine("[4] Zero-GC Audit    : Gen0={0}, Gen1={1}, Gen2={2}",
            GC.CollectionCount(0) - g0, GC.CollectionCount(1) - g1, GC.CollectionCount(2) - g2);
        Console.WriteLine("================================================================");
    }
}
