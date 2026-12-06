using System;
using System.Runtime.CompilerServices;
using TinyUpdate.Core.Extensions;
using TinyUpdate.Core.Logging;

namespace TinyUpdate.Create
{
    /// <summary>
    /// Console logger which also contains WriteLine and Write as <see cref="Console"/>
    /// </summary>
    public class CustomConsoleLogger : ILogger
    {
        public CustomConsoleLogger(string name)
        {
            Name = name;
        }

        public string Name { get; }
        public Level? LogLevel { get; set; }
        public bool HasStringHandler => false;

        public ILogInterpolatedStringHandler? MakeStringHandler(Level level, int literalLength, int formattedCount) => null;

        public void Log(Exception e)
        {
            if (!LogManager.ShouldProcess(LogLevel, Level.Error))
            {
                return;
            }

            Console.Error.WriteLine($"[ERROR - {Name}]: {e.MakeExceptionMessage()}");
        }

        public void Log(Level level, string message) => Log(level, message, null);

        public void Log(Level level, string message, object?[]? prams)
        {
            if (!LogManager.ShouldProcess(LogLevel, level))
            {
                return;
            }

            var textStream = level == Level.Error ? Console.Error : Console.Out;
            message = (prams.CanUsePrams() ? string.Format(message, prams) : message).TrimEnd();
            textStream.WriteLine($"[{level.GetShortCode()} - {Name}]: {message}");
        }

#if NET6_0_OR_GREATER
        public void Log(Level level, [InterpolatedStringHandlerArgument("", "level")] LogInterpolatedStringHandler builder)
        {
            // No string handler; nothing to emit from interpolated builder path.
        }
#endif

        /// <inheritdoc cref="Console.WriteLine(string, object[])"/>
        public void WriteLine(string message = "", params object?[] propertyValues)
        {
            if (propertyValues.CanUsePrams())
            {
                Console.WriteLine(message, propertyValues);
            }
            else
            {
                Console.WriteLine(message);
            }
        }

        /// <inheritdoc cref="Console.Write(string, object[])"/>
        public void Write(string message, params object?[] propertyValues)
        {
            if (propertyValues.CanUsePrams())
            {
                Console.Write(message, propertyValues);
            }
            else
            {
                Console.Write(message);
            }
        }
    }

    /// <summary>
    /// Builder to create <see cref="CustomConsoleLogger"/>
    /// </summary>
    public class CustomLoggerBuilder : LogBuilder
    {
        /// <inheritdoc cref="LogBuilder.CreateLogger"/>
        public override ILogger CreateLogger(string name) => new CustomConsoleLogger(name);
    }
}
