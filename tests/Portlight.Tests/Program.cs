// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Checks.Run();
        if (args.Contains("--live")) Live.Run(args.Contains("--probe"));
        if (args.Contains("--conflict-ui")) Render.Run(Path.GetFullPath(".work/conflict-ui"),true);
        if (args.Contains("--render")) Render.Run(Path.GetFullPath(".work/previews"));
    }
}
