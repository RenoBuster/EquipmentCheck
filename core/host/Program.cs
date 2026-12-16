using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// Runs a Lua script with the LuaJIT library that Path of Building ships (runtime/lua51.dll).
// Usage: luahost.exe <runtime folder> <script>
// Standard input and output belong to the script. It ends when its input closes.
internal static unsafe class Program
{
    private const string Lua = "lua51.dll";

    [DllImport(Lua, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr luaL_newstate();
    [DllImport(Lua, CallingConvention = CallingConvention.Cdecl)] private static extern void luaL_openlibs(IntPtr state);
    [DllImport(Lua, CallingConvention = CallingConvention.Cdecl)] private static extern int luaL_loadfile(IntPtr state, [MarshalAs(UnmanagedType.LPStr)] string file);
    [DllImport(Lua, CallingConvention = CallingConvention.Cdecl)] private static extern int luaL_loadstring(IntPtr state, [MarshalAs(UnmanagedType.LPStr)] string code);
    [DllImport(Lua, CallingConvention = CallingConvention.Cdecl)] private static extern int lua_pcall(IntPtr state, int arguments, int results, int errorHandler);
    [DllImport(Lua, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr lua_tolstring(IntPtr state, int index, IntPtr length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool SetDllDirectory(string folder);

    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: luahost <runtime folder> <script>");
            return 2;
        }

        SetDllDirectory(args[0]);
        NativeLibrary.Load(Path.Combine(args[0], Lua));
        var result = 0;
        // LuaJIT needs a lot of C stack, hence a thread of its own
        var thread = new Thread(() => result = Run(args[0].Replace('\\', '/'), args[1]), 64 << 20);
        thread.Start();
        thread.Join();
        return result;
    }

    private static int Run(string runtime, string script)
    {
        var state = luaL_newstate();
        luaL_openlibs(state);
        var paths = $"package.path='{runtime}/lua/?.lua;{runtime}/lua/?/init.lua;'..package.path; package.cpath='{runtime}/?.dll;'..package.cpath";
        if (luaL_loadstring(state, paths) == 0 && lua_pcall(state, 0, 0, 0) == 0 && luaL_loadfile(state, script) == 0 && lua_pcall(state, 0, 0, 0) == 0) return 0;
        Console.Error.WriteLine("LUA: " + Marshal.PtrToStringUTF8(lua_tolstring(state, -1, IntPtr.Zero)));
        return 1;
    }
}
