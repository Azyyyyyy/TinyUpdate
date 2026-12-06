using System;
using System.Runtime.CompilerServices;
using TinyUpdate.Core.Logging;

namespace TinyUpdate.Core.Tests.Logging
{
    internal class DisposableDummyLogger : ILogger, IDisposable
    {
        public DisposableDummyLogger(string name)
        {
            Name = name;
        }

        public string Name { get; }
        public Level? LogLevel { get; set; }
        public bool HasStringHandler => false;

        public ILogInterpolatedStringHandler? MakeStringHandler(Level level, int literalLength, int formattedCount) => null;

        public void Log(Exception e) => throw new NotImplementedException();
        public void Log(Level level, string message) => throw new NotImplementedException();
        public void Log(Level level, string message, object?[]? prams) => throw new NotImplementedException();

#if NET6_0_OR_GREATER
        public void Log(Level level, [InterpolatedStringHandlerArgument("", "level")] LogInterpolatedStringHandler builder) =>
            throw new NotImplementedException();
#endif

        public void Dispose()
        {
        }
    }

    internal class DisposableDummyLoggerBuilder : LogBuilder
    {
        public override ILogger CreateLogger(string name) => new DummyLogger(name);
    }
}
