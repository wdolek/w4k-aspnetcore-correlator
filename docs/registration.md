## DI Registration

Apart of registering default implementations of `ICorrelationContextFactory` and `ICorrelationEmitter`, you can
also provide own implementation.

<!-- snippet: registration-custom-chain -->
```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddCorrelator()
    .WithCorrelationContextFactory<MyLittleCorrelationContextFactory>()
    .WithCorrelationEmitter<MyLittleCorrelationEmitter>();
```

### Simple registration

<!-- snippet: registration-simple -->
```csharp
builder.Services.AddDefaultCorrelator();

// or
builder.Services.AddDefaultCorrelator(options => { /* */ });
```

### Custom registration

<!-- snippet: registration-builder -->
```csharp
ICorrelatorBuilder correlationBuilder = builder.Services.AddCorrelator();

// or
correlationBuilder = builder.Services.AddCorrelator(options => { /* */ });
```

... and then either of:

<!-- snippet: registration-components -->
```csharp
// correlation context factory
correlationBuilder.WithDefaultCorrelationContextFactory(); // default implementation
correlationBuilder.WithCorrelationContextFactory<MyLittleCorrelationContextFactory>(); // type registration

// correlation emitter
correlationBuilder.WithDefaultCorrelationEmitter(); // default implementation
correlationBuilder.WithCorrelationEmitter<MyLittleCorrelationEmitter>(); // type registration
```

Both `ICorrelationContextFactory` and `ICorrelationEmitter` are registered as singletons.

Note that only one component can be registered. Any attempt to register another implementation of same interface will
end up with exception.

### Correlation value validator

Optionally, you can register correlation validator like this (by default, no validator is registered):

<!-- snippet: registration-validator -->
```csharp
// shipped default validator: non-empty value, max 80 characters,
// characters safe for logging only
correlationBuilder.WithDefaultValidator();

// length-only validator
correlationBuilder.WithValidator(new CorrelationValueLengthValidator(64));
```

`ICorrelationValidator` is registered as singleton.

Note that you can register only one validator! If you need to use multiple validators, implement composite validator
yourself.
