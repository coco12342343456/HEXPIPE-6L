# HEXPIPE-6L & WORLD_8K_CORE (Public Release)
**Author / Signature:** `jk`

Zero-GC, 48-bit (6-Byte) 6-Lane Bit-Packed Telemetry, Massive Fan-In Core, and 8K World Grid (`7680x4320`) Distance Culling Engine.

---

## 1. Architecture & 48-Bit (6-Byte) Frame Layout
Every packet is packed into a single 64-bit CPU register (`ulong`, **0 Heap Allocations / Zero-GC**):

| Field | Bits | Range | Purpose |
| :--- | :--- | :--- | :--- |
| `L0` | `0..5` | `0–63` | Clock / Frame Sync |
| `L1` | `6..11` | `0–63` | ZoneX (8K Macro-Grid: `WorldX / 120`) |
| `L2` | `12..17` | `0–63` | ZoneY (8K Macro-Grid: `WorldY / 68`) |
| `L3` | `18..23` | `0–63` | LUT Index / Action / State (`0–63`) |
| `L4` | `24..29` | `0–63` | LOD / Health / Metric (`0–63`) |
| `L5` | `30..35` | `0–63` | **6-bit XOR Shield** (`L0 ^ L1 ^ L2 ^ L3 ^ L4`) |
| `SessionKey` | `36..47` | `0–4095` | Configurable 12-bit Session Key (e.g. `0xA5A`) |

### Built-In Integrity & Rollback (`IsPure` + `LastGoodReg`)
* Every incoming 6-byte frame is verified in 1 CPU cycle (`XOR Shield` + `SessionKey`).
* Any single-bit flip across all 48 bits (`48/48 = 100%`) is rejected immediately and rolled back to `LastGoodReg` — preventing corrupted state from ever reaching the simulation.

---

## 2. Verified Benchmarks (Gaming-Safe Mode: `BelowNormal`, 50% CPU)

### A. `HexPipe6L.cs` — Massive Fan-In Core
* **100,000 Live Nodes (10M frames, 5% noise):** `47.50 ms` (**210.54 Mfps**)
* **500,000 Live Nodes (50M frames, 10% rotating noise):** `239.93 ms` (**208.39 Mfps**) | RAM: `11.44 MB`
* **Zero-GC Audit:** `Gen0 = 0`, `Gen1 = 0`, `Gen2 = 0`

### B. `WORLD_8K_CORE.cs` — 8K World Grid (`7680x4320`) + Distance Culling
* **1,000,000 Live 8K Nodes (20M spatial evals):** `44.96 ms` (**2.25 ms/tick -> 445 FPS cap**) | RAM: `22.89 MB`
* **48-Bit Flip Torture:** `48/48` single-bit flips caught (`100%`)
* **10,000,000 Chaos Fuzz:** `9,999,965` rejected (`99.9997%`)
* **Zero-GC Audit:** `Gen0 = 0`, `Gen1 = 0`, `Gen2 = 0`

---

## 3. Build & Run (Windows .NET Framework)
```powershell
# Build & Run HEXPIPE-6L Core
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /optimize+ /out:HexPipe6L.exe HexPipe6L.cs
.\HexPipe6L.exe

# Build & Run WORLD_8K_CORE
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /optimize+ /out:WORLD_8K_CORE.exe WORLD_8K_CORE.cs
.\WORLD_8K_CORE.exe
```

---

## 4. License & Disclaimer (Free Public Release / No Liability)
* **Free & Open for Everyone (MIT License):** This project is released **100% free as a public community resource** — anyone may use, copy, modify, merge, publish, distribute, and build upon it freely.
* **No Warranty / No Liability ("AS IS"):** THIS SOFTWARE IS PROVIDED **"AS IS"**, WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. IN NO EVENT SHALL THE AUTHOR (`jk`) BE LIABLE FOR ANY CLAIM, DAMAGES, OR OTHER LIABILITY ARISING FROM, OUT OF, OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE. Use at your own risk.

---
*Signed: **jk***
