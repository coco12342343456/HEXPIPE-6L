using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// CRAFTSMAN_8K_FUSION: Standalone 8K Fusion Engine (Public Release, Signed: jk)
/// - Core: HEXPIPE-6L (48-bit / 6-Byte Frame + Lane 5 XOR Shield + LastGoodReg) + 64-Slot Trig LUT
/// - Pre-Flight: Read-Only Pipe Sniffer (!IsPure rate + <= 0.078 KB/s bandwidth gate)
/// - World: 8K Grid (7680x4320) + Distance Culling (500,000 Active Viewport Nodes)
/// - 4 Opcodes in L4: 0x1=Sakuga_VFX/Kaijoji_Morph, 0x2=PulseZero_Clinical_ECG,
///                    0x3=TB2_1Byte_Voice, 0x4=Shinjuku_MCP_Grid_Bridge
/// - Gaming-Safe: BelowNormal, 2/4 Cores, Zero-GC
/// </summary>
public struct FusionNode6L
{
    public ulong Reg;
    public ulong LastGoodReg;
    public ushort WorldX;
    public ushort WorldY;

    private const ulong LANE_MASK = 0x3FUL;
    private const ulong KEY_MASK = 0xFFFUL;
    private const ushort SESSION_KEY = 0xA5A;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Pack(byte clk, ushort wx, ushort wy, byte lutIdx, byte opcode, byte subVal)
    {
        ulong u0 = (ulong)(clk & 0x3F);
        ulong u1 = (ulong)((wx / 120) & 0x3F);
        ulong u2 = (ulong)((wy / 68) & 0x3F);
        ulong u3 = (ulong)(lutIdx & 0x3F);
        ulong u4 = (ulong)(((opcode & 0x7) << 3) | (subVal & 0x7));
        ulong l5 = u0 ^ u1 ^ u2 ^ u3 ^ u4;
        ulong wk = (ulong)SESSION_KEY;
        return u0 | (u1 << 6) | (u2 << 12) | (u3 << 18) | (u4 << 24) | (l5 << 30) | (wk << 36);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool PeekIsPure(ulong frame)
    {
        ulong u0 = frame & LANE_MASK;
        ulong u1 = (frame >> 6) & LANE_MASK;
        ulong u2 = (frame >> 12) & LANE_MASK;
        ulong u3 = (frame >> 18) & LANE_MASK;
        ulong u4 = (frame >> 24) & LANE_MASK;
        ulong l5 = (frame >> 30) & LANE_MASK;
        ulong wk = (frame >> 36) & KEY_MASK;
        return (l5 == (u0 ^ u1 ^ u2 ^ u3 ^ u4)) && (wk == SESSION_KEY);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte PeekOpcode(ulong frame)
    {
        return (byte)(((frame >> 24) & LANE_MASK) >> 3);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Ingest(ulong frame)
    {
        if (PeekIsPure(frame))
        {
            Reg = frame;
            LastGoodReg = frame;
            return true;
        }
        Reg = LastGoodReg;
        return false;
    }

    public static void ToHex6B(ulong frame, byte[] dest6)
    {
        for (int i = 0; i < 6; i++)
            dest6[i] = (byte)((frame >> (i * 8)) & 0xFF);
    }
}

class Craftsman8KFusionRunner
{
    const int WORLD_W = 7680;
    const int WORLD_H = 4320;
    const int ACTIVE_NODES = 500000;
    const double BW_CEILING_KBS = 0.078;

    static readonly double[] TRIG_LUT = new double[64];

    static void InitTrigLut()
    {
        for (int i = 0; i < 64; i++)
        {
            double rad = (i * 5.625) * (Math.PI / 180.0);
            TRIG_LUT[i] = Math.Sin(rad) + Math.Cos(rad);
        }
    }

    static bool RunPreFlightSniffer(double streamHz)
    {
        // Read-Only Pipe Sniffer: inspects 10,000 probe frames without mutating any state
        int total = 10000, impure = 0;
        for (int i = 0; i < total; i++)
        {
            byte op = (byte)((i & 3) + 1);
            ulong probe = FusionNode6L.Pack((byte)(i & 63), (ushort)((i * 37) % WORLD_W), (ushort)((i * 53) % WORLD_H), (byte)(i & 63), op, 5);
            if ((i % 200) == 0) probe ^= (1UL << 18); // 0.5% simulated line noise
            if (!FusionNode6L.PeekIsPure(probe)) impure++;
        }
        double bwKBs = (6.0 * streamHz) / 1024.0;
        double impurePct = (impure * 100.0) / total;
        bool pass = (bwKBs <= BW_CEILING_KBS) && (impurePct < 5.0);

        Console.WriteLine("[PRE-FLIGHT SNIFFER (READ-ONLY)]");
        Console.WriteLine("  Probed: {0:N0} frames | !IsPure: {1} ({2:F2}%) | StreamBW: {3:F4} KB/s (Limit <= {4:F3} KB/s) -> {5}",
            total, impure, impurePct, bwKBs, BW_CEILING_KBS, pass ? "GATE_OPEN" : "GATE_BLOCKED");
        return pass;
    }

    static void Main()
    {
        using (var proc = Process.GetCurrentProcess())
            proc.PriorityClass = ProcessPriorityClass.BelowNormal;

        int safeThreads = Math.Max(1, Environment.ProcessorCount / 2);
        InitTrigLut();

        Console.WriteLine("======================================================================");
        Console.WriteLine("  CRAFTSMAN_8K_FUSION | HEXPIPE-6L + 64-SLOT + 8K GRID + 4 OPCODES");
        Console.WriteLine("  Gaming-Safe: BelowNormal | {0}/{1} Cores | Active Pool: {2:N0}",
            safeThreads, Environment.ProcessorCount, ACTIVE_NODES);
        Console.WriteLine("======================================================================");

        // Stage 1: Pre-Flight Read-Only Sniffer (13Hz = 0.0762 KB/s <= 0.078 KB/s)
        if (!RunPreFlightSniffer(13.0))
        {
            Console.WriteLine("ABORTED BY PRE-FLIGHT SNIFFER.");
            return;
        }

        // Stage 2: 4-Opcode Direct Verification & 6-Byte Hex Printout
        byte[] hex6 = new byte[6];
        string[] opNames = { "", "0x1:Sakuga_VFX/Kaijoji_Morph", "0x2:PulseZero_Clinical_ECG", "0x3:TB2_1Byte_Voice", "0x4:Shinjuku_MCP_Grid_Bridge" };
        Console.WriteLine("[4-OPCODE 6-BYTE FRAME VERIFICATION]");
        for (byte op = 1; op <= 4; op++)
        {
            ulong f = FusionNode6L.Pack(op, (ushort)(1920 * op - 100), (ushort)(900 * op), (byte)(op * 5), op, 7);
            FusionNode6L.ToHex6B(f, hex6);
            Console.WriteLine("  {0,-30} -> 6B Hex: [{1}] | Pure={2}",
                opNames[op], BitConverter.ToString(hex6), FusionNode6L.PeekIsPure(f));
        }

        // Stage 3: 8K World Grid (7680x4320) + Distance Culling (500,000 Nodes x 20 Ticks)
        FusionNode6L[] nodes = new FusionNode6L[ACTIVE_NODES];
        for (int i = 0; i < ACTIVE_NODES; i++)
        {
            nodes[i].WorldX = (ushort)((i * 37) % WORLD_W);
            nodes[i].WorldY = (ushort)((i * 53) % WORLD_H);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);

        const int TICKS = 20;
        const int CULL_R2 = 900 * 900;
        long visible = 0, culled = 0, pure = 0, rollback = 0;
        long[] opHits = new long[5];

        var sw = Stopwatch.StartNew();
        Parallel.For(0, safeThreads, new ParallelOptions { MaxDegreeOfParallelism = safeThreads }, t =>
        {
            int chunk = ACTIVE_NODES / safeThreads;
            int start = t * chunk;
            int end = (t == safeThreads - 1) ? ACTIVE_NODES : start + chunk;
            long lv = 0, lc = 0, lp = 0, lr = 0;
            long o1 = 0, o2 = 0, o3 = 0, o4 = 0;

            for (int tick = 0; tick < TICKS; tick++)
            {
                int px = (3840 + tick * 8) % WORLD_W;
                int py = (2160 + tick * 4) % WORLD_H;
                byte clk = (byte)(tick & 63);

                for (int i = start; i < end; i++)
                {
                    int dx = nodes[i].WorldX - px;
                    int dy = nodes[i].WorldY - py;
                    int d2 = dx * dx + dy * dy;
                    if (d2 > CULL_R2) { lc++; continue; }

                    lv++;
                    byte lutIdx = (byte)((i + tick) & 63);
                    byte op = (byte)(((i + tick) & 3) + 1); // 0x1..0x4
                    byte sub = (byte)(d2 < (CULL_R2 / 4) ? 7 : 3);
                    ulong frame = FusionNode6L.Pack(clk, nodes[i].WorldX, nodes[i].WorldY, lutIdx, op, sub);

                    if ((i % 100) == 0) frame ^= (1UL << 12); // 1% noise

                    if (nodes[i].Ingest(frame))
                    {
                        lp++;
                        if (op == 1) o1++; else if (op == 2) o2++; else if (op == 3) o3++; else o4++;
                    }
                    else
                    {
                        lr++;
                    }
                }
            }
            Interlocked.Add(ref visible, lv);
            Interlocked.Add(ref culled, lc);
            Interlocked.Add(ref pure, lp);
            Interlocked.Add(ref rollback, lr);
            Interlocked.Add(ref opHits[1], o1);
            Interlocked.Add(ref opHits[2], o2);
            Interlocked.Add(ref opHits[3], o3);
            Interlocked.Add(ref opHits[4], o4);
        });
        sw.Stop();

        double msPerTick = sw.Elapsed.TotalMilliseconds / TICKS;
        Console.WriteLine("[8K WORLD + 500K NODES DISTANCE CULLING]");
        Console.WriteLine("  Runtime  : {0:F2} ms for 20 ticks ({1:F2} ms/tick -> {2:F0} FPS cap)",
            sw.Elapsed.TotalMilliseconds, msPerTick, 1000.0 / msPerTick);
        Console.WriteLine("  Culling  : Visible={0:N0} | Culled={1:N0}", visible, culled);
        Console.WriteLine("  Shield   : Pure={0:N0} | Rollback(LastGoodReg)={1:N0}", pure, rollback);
        Console.WriteLine("  OpCounts : 0x1={0:N0} | 0x2={1:N0} | 0x3={2:N0} | 0x4={3:N0}",
            opHits[1], opHits[2], opHits[3], opHits[4]);
        Console.WriteLine("  Zero-GC  : Gen0={0}, Gen1={1}, Gen2={2}",
            GC.CollectionCount(0) - g0, GC.CollectionCount(1) - g1, GC.CollectionCount(2) - g2);
        Console.WriteLine("======================================================================");
    }
}

