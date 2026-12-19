using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace W4k.AspNetCore.Correlator.Logging;

public class CorrelatedLoggerStateTests
{
    [Test]
    public async Task Ctor_ExpectStringValueAndStructure()
    {
        // arrange
        var correlationKey = "CorrelationKey";
        var correlationId = CorrelationId.FromString("correlation_id");

        // act
        var state = new CorrelatedLoggerState("CorrelationKey", correlationId);

        // assert
        await Assert.That(state.ToString()).IsEqualTo("CorrelationKey:correlation_id");

        await Assert.That(state).IsAssignableTo<IEnumerable<KeyValuePair<string, object>>>();
        await Assert.That(state).IsAssignableTo<IReadOnlyList<KeyValuePair<string, object>>>();
        await Assert.That(state.Count).IsEqualTo(1);
        await Assert.That(state[0].Key).IsEqualTo(correlationKey);
        await Assert.That(state[0].Value).IsEqualTo(correlationId);

        var stateArray = state.ToArray();
        await Assert.That(stateArray).HasSingleItem();
        await Assert.That(stateArray[0].Key).IsEqualTo(correlationKey);
        await Assert.That(stateArray[0].Value).IsEqualTo(correlationId);
    }

    [Test]
    [Arguments(-1)]
    [Arguments(1)]
    public async Task Indexer_WhenOutOfRange_ExpectArgumentOutOfRangeException(int index)
    {
        // arrange
        var state = new CorrelatedLoggerState("CorrelationKey", CorrelationId.FromString("correlation_id"));

        // act & assert
        await Assert.That(() => state[index]).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task ToString_WhenCalledMultipleTimes_ExpectCachedInstance()
    {
        // arrange
        var state = new CorrelatedLoggerState("CorrelationKey", CorrelationId.FromString("correlation_id"));

        // act
        var first = state.ToString();
        var second = state.ToString();

        // assert
        await Assert.That(second).IsSameReferenceAs(first);
    }
}