using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using W4k.AspNetCore.Correlator.Context.Types;
using W4k.AspNetCore.Correlator.Http;

namespace W4k.AspNetCore.Correlator.Context;

public class CorrelationContextContainerTests
{
    private readonly Mock<ICorrelationContextFactory> _factory;

    public CorrelationContextContainerTests()
    {
        _factory = Mock.Of<ICorrelationContextFactory>();
    }

    [Test]
    public void CreateScope_ExpectCorrelationContextFactoryBeingCalled()
    {
        // arrange
        var httpContext = new DefaultHttpContext();

        // act
        var container = new CorrelationContextContainer(_factory.Object);
        using var scope = container.CreateScope(httpContext);

        // assert
        _factory.CreateContext(httpContext).WasCalled(Times.Once);
    }

    [Test]
    public async Task CreateScope_ExpectCorrelationContextPresent()
    {
        // arrange
        var httpContext = new DefaultHttpContext();

        var correlationId = CorrelationId.FromString("123");
        var correlationContext = new RequestCorrelationContext(correlationId, HttpHeaders.CorrelationId);

        _factory
            .CreateContext(Any<HttpContext>())
            .Returns(correlationContext);

        // act
        var container = new CorrelationContextContainer(_factory.Object);
        using var scope = container.CreateScope(httpContext);

        // assert
        // -> container content
        await Assert.That(container.CorrelationContext).IsEqualTo(correlationContext);
        await Assert.That(container.CorrelationContext.CorrelationId).IsEqualTo(correlationId);

        // -> scope content
        await Assert.That(scope.CorrelationContext).IsEqualTo(correlationContext);
        await Assert.That(scope.CorrelationContext.CorrelationId).IsEqualTo(correlationId);
    }

    [Test]
    public async Task GetCorrelationContext_WhenContainerNotPopulated_ExpectEmptyCorrelationContext()
    {
        // arrange
        var container = new CorrelationContextContainer(_factory.Object);
        var correlationContext = container.CorrelationContext;

        // assert
        await Assert.That(correlationContext).IsTypeOf<EmptyCorrelationContext>();
    }

    [Test]
    public async Task DisposeScope_ExpectCorrelationContextCleared()
    {
        // arrange
        var httpContext = new DefaultHttpContext();
        var correlationContext = new RequestCorrelationContext(CorrelationId.FromString("123"), HttpHeaders.CorrelationId);

        _factory
            .CreateContext(Any<HttpContext>())
            .Returns(correlationContext);

        var container = new CorrelationContextContainer(_factory.Object);
        var scope = container.CreateScope(httpContext);

        // act
        scope.Dispose();

        // assert
        await Assert.That(container.CorrelationContext).IsSameReferenceAs(EmptyCorrelationContext.Instance);
    }

    [Test]
    public async Task DisposeScope_WhenForkedTaskOutlivesScope_ExpectForkedTaskRetainsCorrelationContext()
    {
        // arrange
        var httpContext = new DefaultHttpContext();
        var correlationContext = new RequestCorrelationContext(CorrelationId.FromString("123"), HttpHeaders.CorrelationId);

        _factory
            .CreateContext(Any<HttpContext>())
            .Returns(correlationContext);

        var container = new CorrelationContextContainer(_factory.Object);
        var scopeDisposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<CorrelationContext> childTask;

        // act
        using (container.CreateScope(httpContext))
        {
            childTask = Task.Run(async () =>
            {
                await scopeDisposed.Task;
                return container.CorrelationContext;
            });
        }

        // assert - caller's flow is cleared, forked flow retains the immutable context
        await Assert.That(container.CorrelationContext).IsSameReferenceAs(EmptyCorrelationContext.Instance);

        scopeDisposed.SetResult();
        var childContext = await childTask;

        await Assert.That(childContext).IsSameReferenceAs(correlationContext);
    }

    [Test]
    public async Task DisposeDefaultScope_ExpectNoException()
    {
        // act & assert
        await Assert.That(() => default(CorrelationScope).Dispose()).ThrowsNothing();
    }
}