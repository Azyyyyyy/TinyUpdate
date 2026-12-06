using System;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using TinyUpdate.Core.Extensions;
using TinyUpdate.Core.Logging;

namespace TinyUpdate.Test
{
    public class TestLogger : ILogger
    {
        public TestLogger(string name)
        {
            Name = name;
        }

        public string Name { get; }
        public Level? LogLevel { get; set; }
        public bool HasStringHandler => false;

        public ILogInterpolatedStringHandler? MakeStringHandler(Level level, int literalLength, int formattedCount) => null;

        public void Log(Exception e)
        {
            if (LogManager.ShouldProcess(LogLevel, Level.Error))
            {
                TestContext.Error.WriteLine($"[ERROR - {Name}]: {e.MakeExceptionMessage()}");
            }
        }

        public void Log(Level level, string message) => Log(level, message, null);

        public void Log(Level level, string message, object?[]? prams)
        {
            if (!LogManager.ShouldProcess(LogLevel, level))
            {
                return;
            }

            message = prams.CanUsePrams() ? string.Format(message, prams) : message;
            var output = $"[{level.GetShortCode()} - {Name}]: {message}";
            if (level == Level.Error)
            {
                TestContext.Error.WriteLine(output);
            }
            else
            {
                TestContext.Out.WriteLine(output);
            }
        }

#if NET6_0_OR_GREATER
        public void Log(Level level, [InterpolatedStringHandlerArgument("", "level")] LogInterpolatedStringHandler builder)
        {
        }
#endif
    }

    public class TestLoggerBuilder : LogBuilder
    {
        public override ILogger CreateLogger(string name) => new TestLogger(name);
    }
}
