using NUnit.Framework;
using TinyUpdate.Core.Logging;
using TinyUpdate.Test;

namespace TinyUpdate.Binary.Tests
{
    [SetUpFixture]
    public class SetUpTests
    {
        [OneTimeSetUp]
        public void RunBeforeAnyTests()
        {
            LogManager.AddLogBuilder(new TestLoggerBuilder());
        }
    }
}