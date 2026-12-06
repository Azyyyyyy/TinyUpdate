using System;
using NUnit.Framework;
using TinyUpdate.Core.Logging;
using TinyUpdate.Core.Logging.Loggers;
using TinyUpdate.Core.Logging.Loggers.Console;

namespace TinyUpdate.Core.Tests.Logging
{
    [NonParallelizable]
    public class LogManagerTest
    {
        [Test]
        [Order(0)]
        public void CreateLogger_0LoggersGivesEmptyLogger()
        {
            var logBuilders = LogManager.LogBuilders;
            LogManager.LogBuilders = Array.Empty<LogBuilder>();

            try
            {
                var l = LogManager.CreateLogger(string.Empty);
                Assert.IsInstanceOf<EmptyLogger>(l,
                    "We should of been given an EmptyLogger but got {0}", nameof(l));
            }
            finally
            {
                LogManager.LogBuilders = logBuilders;
            }
        }
        
        [Test]
        [Order(1)]
        public void CreateLogger_1LoggerGivesActualLogger()
        {
            var oldLoggers = LogManager.LogBuilders;
            LogManager.LogBuilders = new LogBuilder[] { new DummyLoggerBuilder() };

            try
            {
                var l = LogManager.CreateLogger(string.Empty);
                Assert.IsInstanceOf<DummyLogger>(l,
                    "We should of been given an DummyLogger but got {0}", nameof(l));
            }
            finally
            {
                LogManager.LogBuilders = oldLoggers;
            }
        }

        [Test]
        [Order(2)]
        public void CreateLogger_2OrMoreLoggersGivesWrapperLogger()
        {
            var oldLoggers = LogManager.LogBuilders;
            LogManager.LogBuilders = new LogBuilder[]
            {
                new DummyLoggerBuilder(),
                new ConsoleLoggerBuilder()
            };
            var l = LogManager.CreateLogger(string.Empty);

            try
            {
                Assert.IsInstanceOf<WrapperLogger>(l,
                    "We should of been given an WrapperLogger but got {0}", nameof(l));
                ((IDisposable)l).Dispose();
            
                Array.Resize(ref LogManager.LogBuilders, 3);
                LogManager.LogBuilders[2] = new DisposableDummyLoggerBuilder();
                l = LogManager.CreateLogger(string.Empty);
            
                Assert.IsInstanceOf<WrapperLogger>(l,
                    "We should of been given an WrapperLogger but got {0}", nameof(l));
            }
            finally
            {
                ((IDisposable)l).Dispose();
                LogManager.LogBuilders = oldLoggers;
            }
        }

        [Test]
        public void CreateLogger_CanAddLogBuilder()
        {
            var oldLoggers = LogManager.LogBuilders;
            try
            {
                LogManager.AddLogBuilder(new DummyLoggerBuilder());
            }
            finally
            {
                LogManager.LogBuilders = oldLoggers;
            }
        }

        [Test]
        [TestCase(Level.Trace, null, true, true, true, true)]
        [TestCase(Level.Info, null, false, true, true, true)]
        [TestCase(Level.Warn, null, false, false, true, true)]
        [TestCase(Level.Error, null, false, false, false, true)]
        //We set it as error as it should ignore the global level for the "log" level 
        [TestCase(Level.Error, Level.Trace, true, true, true, true)]
        [TestCase(Level.Error, Level.Info, false, true, true, true)]
        [TestCase(Level.Error, Level.Warn, false, false, true, true)]
        [TestCase(Level.Error, Level.Error, false, false, false, true)]
        public void CreateLogger_ShouldProcessReturnCorrectly(
            Level globalLevel,
            Level? level,
            bool expectedTrace,
            bool expectedInfo,
            bool expectedWarn,
            bool expectedError)
        {
            LogManager.GlobalLevel = globalLevel;
            Assert.True(LogManager.ShouldProcess(level, Level.Trace) == expectedTrace);
            Assert.True(LogManager.ShouldProcess(level, Level.Info) == expectedInfo);
            Assert.True(LogManager.ShouldProcess(level, Level.Warn) == expectedWarn);
            Assert.True(LogManager.ShouldProcess(level, Level.Error) == expectedError);
        }
        
        [Test]
        public void LoggersDisposedAndClearedOnDispose()
        {
            Assert.Ignore();
        }

        [Test]
        public void DoesNotReturnDisposedLogger()
        {
            Assert.Ignore();
        }
    }
}