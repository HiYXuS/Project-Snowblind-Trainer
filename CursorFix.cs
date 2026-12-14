using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace SnowblindTrainer
{
    /// <summary>
    /// Makes the game's menu crosshair sit exactly on the Windows mouse pointer.
    /// <para>
    /// The game moves its own crosshair from raw DirectInput deltas, at a speed that doesn't match the pointer
    /// (and differs between X and Y once the widescreen fix stretches the UI), so it drifts away from where the
    /// mouse really is. Every frame the menu script hands the new position to a native (pattern below) that stores
    /// it in two floats. We hook that native: while the game window is active it stores the pointer's position
    /// instead, converted into the game's UI units (480 tall, origin in the centre, Y up). With the window
    /// inactive it runs the game's own code. Works in the front end (Snowblind.exe) and both game modules.
    /// </para>
    /// </summary>
    internal sealed class CursorFix : IDisposable
    {
        private static readonly string[] ProcessNames = { "Snowblind", GameMemory.ProcessName, "Snowblind.MP" };

        // D9 44 24 04 B0 01 D8 0D [mulX] D9 1D [X] D9 44 24 08 D8 0D [mulY] D9 1D [Y] C2 08 00
        // fld [esp+4]; mov al,1; fmul [mulX]; fstp [X]; fld [esp+8]; fmul [mulY]; fstp [Y]; ret 8
        private static readonly byte[] Head = { 0xD9, 0x44, 0x24, 0x04, 0xB0 };
        private const int NativeLength = 37;
        private const uint ScanStart = 0x400000, ScanEnd = 0x1300000, Chunk = 0x10000;
        private const int MaxScans = 120; // about two minutes of one-per-second tries, then give up on that process
        private const int DataOffset = 0x100;

        private readonly Dictionary<int, Target> targets = new Dictionary<int, Target>();

        private sealed class Target
        {
            public IntPtr Handle;
            public uint Site;      // 0 until found
            public uint Cave;      // 0 until written
            public uint DataScale; // address of the kxh/kxw floats
            public byte[] Native;  // the game's own 37 bytes (unhooked form)
            public int Scans;
            public bool Hooked;
            public bool? WideUi;
        }

        /// <summary>Number of game processes currently patched.</summary>
        public int HookedCount { get; private set; }

        /// <summary>
        /// Call about once a second. <paramref name="wideUiCheck"/> says whether the widescreen fix is scaling the UI
        /// to the screen height; it's only asked while a game process is around.
        /// </summary>
        public void Poll(bool enabled, Func<bool> wideUiCheck)
        {
            bool? wide = null;
            var alive = new HashSet<int>();
            foreach (string name in ProcessNames)
            {
                Process[] found;
                try { found = Process.GetProcessesByName(name); }
                catch { continue; }
                foreach (Process p in found)
                {
                    using (p)
                    {
                        alive.Add(p.Id);
                        if (!targets.ContainsKey(p.Id))
                        {
                            IntPtr h = Native.OpenProcess(Native.PROCESS_VM_OPERATION | Native.PROCESS_VM_READ | Native.PROCESS_VM_WRITE |
                                                          Native.PROCESS_QUERY_INFORMATION | Native.SYNCHRONIZE, false, p.Id);
                            if (h == IntPtr.Zero)
                                continue;
                            targets[p.Id] = new Target { Handle = h };
                        }
                    }
                }
            }

            var gone = new List<int>();
            foreach (var pair in targets)
            {
                Target t = pair.Value;
                if (!alive.Contains(pair.Key) || Native.WaitForSingleObject(t.Handle, 0) != Native.WAIT_TIMEOUT)
                {
                    gone.Add(pair.Key);
                    continue;
                }

                if (!enabled)
                {
                    if (t.Hooked)
                        Unhook(t);
                    continue;
                }

                if (t.Site == 0)
                {
                    if (t.Scans >= MaxScans)
                        continue;
                    t.Scans++;
                    Find(t); // the front end is packed, so this can take a few tries
                    if (t.Site == 0)
                        continue;
                }
                bool wideUi = wide ?? (wide = wideUiCheck()).Value;
                if (t.WideUi != wideUi && t.Cave != 0)
                    WriteScale(t, wideUi);
                if (!t.Hooked)
                    Hook(t, wideUi);
            }
            foreach (int pid in gone)
            {
                Native.CloseHandle(targets[pid].Handle);
                targets.Remove(pid);
            }

            int hooked = 0;
            foreach (Target t in targets.Values)
                if (t.Hooked)
                    hooked++;
            HookedCount = hooked;
        }

        /// <summary>Puts the game's code back in every process (the cave stays allocated: a frame may be running in it).</summary>
        public void Dispose()
        {
            foreach (Target t in targets.Values)
            {
                if (t.Hooked)
                    Unhook(t);
                Native.CloseHandle(t.Handle);
            }
            targets.Clear();
            HookedCount = 0;
        }

        private void Find(Target t)
        {
            var image = new byte[ScanEnd - ScanStart];
            var buffer = new byte[Chunk];
            for (uint a = ScanStart; a < ScanEnd; a += Chunk)
                if (Native.ReadProcessMemory(t.Handle, P(a), buffer, (int)Chunk, out IntPtr read) && read.ToInt32() == Chunk)
                    Buffer.BlockCopy(buffer, 0, image, (int)(a - ScanStart), (int)Chunk);

            for (int i = 0; i + NativeLength <= image.Length; i++)
            {
                if (image[i + 5] != 0x01 || image[i + 6] != 0xD8 || image[i + 7] != 0x0D || image[i + 12] != 0xD9 || image[i + 13] != 0x1D ||
                    image[i + 18] != 0xD9 || image[i + 19] != 0x44 || image[i + 20] != 0x24 || image[i + 21] != 0x08 ||
                    image[i + 22] != 0xD8 || image[i + 23] != 0x0D || image[i + 28] != 0xD9 || image[i + 29] != 0x1D ||
                    image[i + 34] != 0xC2 || image[i + 35] != 0x08 || image[i + 36] != 0x00)
                    continue;

                bool original = image[i] == Head[0] && image[i + 1] == Head[1] && image[i + 2] == Head[2] && image[i + 3] == Head[3] && image[i + 4] == Head[4];
                bool leftover = image[i] == 0xE9; // hooked by an earlier trainer run that didn't get to clean up
                if (!original && !leftover)
                    continue;

                var native = new byte[NativeLength];
                Array.Copy(image, i, native, 0, NativeLength);
                Array.Copy(Head, native, Head.Length);
                t.Native = native;
                t.Site = ScanStart + (uint)i;
                if (leftover)
                    Unhook(t); // its cave belongs to another run; ours replaces it
                return;
            }
        }

        private void Hook(Target t, bool wideUi)
        {
            if (t.Cave == 0 && !WriteCave(t, wideUi))
                return;
            var jump = new byte[5];
            jump[0] = 0xE9;
            Rel32(jump, 1, t.Site + 5, t.Cave);
            t.Hooked = WriteCode(t.Handle, t.Site, jump);
        }

        private void Unhook(Target t)
        {
            if (WriteCode(t.Handle, t.Site, Head))
                t.Hooked = false;
        }

        private bool WriteCave(Target t, bool wideUi)
        {
            IntPtr mem = Native.VirtualAllocEx(t.Handle, IntPtr.Zero, (UIntPtr)0x200u, Native.MEM_COMMIT_RESERVE, Native.PAGE_EXECUTE_READWRITE);
            if (mem == IntPtr.Zero)
                return false;
            uint cave = (uint)mem.ToInt32();
            uint data = cave + DataOffset;
            uint xAddr = BitConverter.ToUInt32(t.Native, 14);
            uint yAddr = BitConverter.ToUInt32(t.Native, 30);

            // System DLLs sit at the same address in every 32-bit process for this boot, so our own
            // (x86) GetProcAddress results are valid inside the game too.
            IntPtr user32 = Native.GetModuleHandle("user32.dll");
            uint[] imports =
            {
                Proc(user32, "GetActiveWindow"), Proc(user32, "GetCursorPos"),
                Proc(user32, "ScreenToClient"), Proc(user32, "GetClientRect"),
            };
            foreach (uint f in imports)
                if (f == 0)
                    return false;

            uint getActive = data, getCursor = data + 4, toClient = data + 8, clientRect = data + 12;
            uint half = data + 16, kxh = data + 20, kxw = data + 24, kyh = data + 28;

            var c = new List<byte>();
            void Op(params byte[] b) => c.AddRange(b);
            void Addr(uint v) => c.AddRange(BitConverter.GetBytes(v));

            Op(0x55, 0x89, 0xE5, 0x56, 0x83, 0xEC, 0x18);              // push ebp; mov ebp,esp; push esi; sub esp,18h
            Op(0xFF, 0x15); Addr(getActive);                           // call [GetActiveWindow]
            Op(0x85, 0xC0);                                            // test eax,eax
            Op(0x0F, 0x84); int jz = c.Count; Addr(0);                 // jz fallback (game not active)
            Op(0x89, 0xC6);                                            // mov esi,eax
            Op(0x54, 0xFF, 0x15); Addr(getCursor);                     // GetCursorPos(&pt)          pt at [esp]
            Op(0x54, 0x56, 0xFF, 0x15); Addr(toClient);                // ScreenToClient(hwnd, &pt)
            Op(0x8D, 0x44, 0x24, 0x08, 0x50, 0x56, 0xFF, 0x15); Addr(clientRect); // GetClientRect(hwnd, &rc) rc at [esp+8]
            // X = (pt.x - right/2) / (bottom*kxh + right*kxw)
            Op(0xDB, 0x04, 0x24);                                      // fild pt.x
            Op(0xDB, 0x44, 0x24, 0x10);                                // fild rc.right
            Op(0xD8, 0x0D); Addr(half);                                // fmul 0.5
            Op(0xDE, 0xE9);                                            // fsubp
            Op(0xDB, 0x44, 0x24, 0x14, 0xD8, 0x0D); Addr(kxh);         // fild rc.bottom; fmul kxh
            Op(0xDB, 0x44, 0x24, 0x10, 0xD8, 0x0D); Addr(kxw);         // fild rc.right; fmul kxw
            Op(0xDE, 0xC1);                                            // faddp
            Op(0xDE, 0xF9);                                            // fdivp
            Op(0xD9, 0x1D); Addr(xAddr);                               // fstp [X]
            // Y = (bottom/2 - pt.y) / (bottom*kyh)
            Op(0xDB, 0x44, 0x24, 0x14, 0xD8, 0x0D); Addr(half);        // fild rc.bottom; fmul 0.5
            Op(0xDB, 0x44, 0x24, 0x04);                                // fild pt.y
            Op(0xDE, 0xE9);                                            // fsubp
            Op(0xDB, 0x44, 0x24, 0x14, 0xD8, 0x0D); Addr(kyh);         // fild rc.bottom; fmul kyh
            Op(0xDE, 0xF9);                                            // fdivp
            Op(0xD9, 0x1D); Addr(yAddr);                               // fstp [Y]
            Op(0x83, 0xC4, 0x18, 0x5E, 0x5D, 0xB0, 0x01, 0xC2, 0x08, 0x00); // add esp,18h; pop esi; pop ebp; mov al,1; ret 8
            int fallback = c.Count;
            Op(0x83, 0xC4, 0x18, 0x5E, 0x5D);                          // add esp,18h; pop esi; pop ebp
            c.AddRange(t.Native);                                      // the game's own code, ends in ret 8

            byte[] code = c.ToArray();
            BitConverter.GetBytes(fallback - (jz + 4)).CopyTo(code, jz);
            if (code.Length > DataOffset)
                return false;

            var block = new byte[32];
            for (int i = 0; i < 4; i++)
                BitConverter.GetBytes(imports[i]).CopyTo(block, i * 4);
            BitConverter.GetBytes(0.5f).CopyTo(block, 16);
            BitConverter.GetBytes(1f / 480f).CopyTo(block, 28);
            if (!WriteCode(t.Handle, data, block) || !WriteCode(t.Handle, cave, code))
                return false;
            t.DataScale = kxh;
            t.Cave = cave;
            return WriteScale(t, wideUi);
        }

        /// <summary>
        /// The horizontal unit: with the widescreen fix's UI scaling, one unit is height/480 pixels (same as vertical);
        /// without it the 640-wide UI is stretched across the window, so one unit is width/640.
        /// </summary>
        private static bool WriteScale(Target t, bool wideUi)
        {
            var block = new byte[8];
            BitConverter.GetBytes(wideUi ? 1f / 480f : 0f).CopyTo(block, 0);
            BitConverter.GetBytes(wideUi ? 0f : 1f / 640f).CopyTo(block, 4);
            bool ok = WriteCode(t.Handle, t.DataScale, block);
            if (ok)
                t.WideUi = wideUi;
            return ok;
        }

        private static uint Proc(IntPtr module, string name) =>
            module == IntPtr.Zero ? 0 : (uint)Native.GetProcAddress(module, name).ToInt32();

        private static bool WriteCode(IntPtr handle, uint address, byte[] data)
        {
            IntPtr at = P(address);
            var size = (UIntPtr)(uint)data.Length;
            bool unprotected = Native.VirtualProtectEx(handle, at, size, Native.PAGE_EXECUTE_READWRITE, out uint oldProtect);
            bool ok = Native.WriteProcessMemory(handle, at, data, data.Length, out IntPtr written) && written.ToInt32() == data.Length;
            if (unprotected)
                Native.VirtualProtectEx(handle, at, size, oldProtect, out _);
            Native.FlushInstructionCache(handle, at, size);
            return ok;
        }

        private static void Rel32(byte[] buffer, int index, uint nextIp, uint target) =>
            BitConverter.GetBytes(unchecked((int)(target - nextIp))).CopyTo(buffer, index);

        private static IntPtr P(uint address) => new IntPtr(unchecked((int)address));
    }
}
