using System;
using System.IO;
using UnityEngine;

namespace Wildfire.Playground
{
    public static class ChannelChecks
    {
        public static void Verify()
        {
            var example = new ChannelReplay(ChannelWindow.Example);
            Check(example.Current.Low.Contact(4) == 0 && example.Current.High.Contact(6) == .75f);
            Check(example.Current.WindX == .4f && example.Current.WindZ == .1f);
            example.Play();
            example.Advance();
            Check(example.Current.Tick == 2 && example.Current.High.Contact(6) == 0);
            example.Seek(0);
            example.Advance();
            Check(!example.Playing && example.Index == 0);
            example.Seek(2);
            example.Play();
            example.Advance();
            Check(!example.Playing && example.Current.Low.Depth == 0);
            try
            {
                _ = new ChannelReplay(new[] { ChannelWindow.Example[1] });
                throw new Exception("Accepted skipped ticks");
            }
            catch (InvalidDataException) { }
            Debug.Log("Synthetic channel replay passed.");
            var path = Environment.GetEnvironmentVariable("WILDFIRE_CHANNEL_TRACE");
            if (string.IsNullOrEmpty(path)) return;
            var replay = new ChannelReplay(File.ReadLines(path));
            Check(replay.Frames.Length == 65);
            Check(replay.Frames[14].Low.Depth == 0 && replay.Frames[14].High.Depth > 0);
            Check(replay.Frames[21].Low.Contact(4) > 0 && replay.Frames[21].Low.Contact(4) < 1);
            Check(replay.Frames[29].Low.Contact(4) == 1);
            Check(replay.Frames[38].Low.Depth == 0);
            Check(replay.Frames[54].High.Taint > .9f && replay.Frames[54].Low.Depth == 0);
            Check(replay.Frames[63].Low.Taint > .9f);
            Debug.Log("Native channel replay passed.");
        }

        private static void Check(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            if (!condition) throw new Exception("Channel replay failed at line " + line);
        }
    }
}
