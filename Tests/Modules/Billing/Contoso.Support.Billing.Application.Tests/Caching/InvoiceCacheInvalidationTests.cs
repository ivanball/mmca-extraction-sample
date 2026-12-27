using System.Reflection;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MMCA.Common.Application.Interfaces;
using MMCA.Common.Application.UseCases.Contracts;
using MMCA.Common.Application.UseCases.Crud;
using MMCA.Common.Application.UseCases.Decorators;
using MMCA.Common.Application.UseCases.Markers;
using MMCA.Common.Shared.Abstractions;
using Contoso.Support.Billing.Application.Billing;
using Contoso.Support.Billing.Application.Billing.UseCases.AddComment;
using Contoso.Support.Billing.Application.Billing.UseCases.ChangeStatus;
using Contoso.Support.Billing.Application.Billing.UseCases.Create;
using Contoso.Support.Billing.Application.Billing.UseCases.Delete;
using Contoso.Support.Billing.Application.Billing.UseCases.EditComment;
using Contoso.Support.Billing.Application.Billing.UseCases.GetById;
using Contoso.Support.Billing.Application.Billing.UseCases.RemoveComment;
using Contoso.Support.Billing.Domain.Billing;
using Contoso.Support.Billing.Shared.Billing;

namespace Contoso.Support.Billing.Application.Tests.Caching;

/// <summary>
/// Worked example of the framework's caching pair: a query that implements
/// <see cref="IQueryCacheable"/> is served from cache until a command that implements
/// <see cref="ICacheInvalidating"/> evicts its prefix, and only when that command succeeds.
/// <para>
/// The two real framework decorators are wired around stub handlers, so the tests exercise the
/// extension point rather than the database, and they hold against any cache substrate: the double
/// below is a plain dictionary, not <c>IMemoryCache</c> and not Redis.
/// </para>
/// </summary>
public class InvoiceCacheInvalidationTests
{
    private const InvoiceIdentifierType InvoiceId = 7;

    /// <summary>
    /// The concurrency token every conditional write states. Caching does not read it, but the
    /// commands require it (ADR-035), so one value serves every command built here.
    /// </summary>
    private static readonly byte[] ClientToken = [1, 2, 3, 4];

    /// <summary>
    /// The commands the hand-kept list held before discovery replaced it. A floor, not the source of
    /// what is checked: <see cref="Discovery_FindsAtLeastEveryCommandTheOldHandListNamed"/> asserts
    /// discovery finds each of them, so a change to the discovery cannot silently shrink coverage.
    /// </summary>
    private static readonly Type[] HandListedBeforeDiscovery =
    [
        typeof(InvoiceCreateRequest),
        typeof(UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>),
        typeof(DeleteInvoiceCommand),
        typeof(ChangeInvoiceStatusCommand),
        typeof(AddCommentCommand),
        typeof(EditCommentCommand),
        typeof(RemoveCommentCommand),
    ];

    /// <summary>
    /// The update command is the framework's generic one, and its default <c>CachePrefix</c> is the
    /// aggregate-prefix convention (<c>{entity full name}:</c>), which is what
    /// <see cref="InvoiceCacheKeys.Prefix"/> is derived from: the two agree with nothing to configure.
    /// Built once here so the shape flags reach a single object initializer.
    /// </summary>
    /// <param name="title">The new title.</param>
    /// <returns>An update command for <see cref="InvoiceId"/>.</returns>
    private static UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType> UpdateCommand(string title) =>
        new(
            InvoiceId,
            new InvoiceUpdateRequest
            {
                Title = title,
                Description = "Returns a 500.",
            },
            ClientToken);

    /// <summary>
    /// The framework's read decorator around a stub handler. Its logger is a constructor
    /// requirement, and a test has nothing to say through it, so the null one serves every case.
    /// </summary>
    /// <param name="handler">The handler the decorator wraps.</param>
    /// <param name="cache">The cache substrate under test.</param>
    /// <returns>The decorator to exercise.</returns>
    private static CachingQueryDecorator<GetInvoiceByIdQuery, Result<InvoiceDTO>> ReadDecorator(
        IQueryHandler<GetInvoiceByIdQuery, Result<InvoiceDTO>> handler,
        ICacheService cache) =>
        new(handler, cache, NullLogger<CachingQueryDecorator<GetInvoiceByIdQuery, Result<InvoiceDTO>>>.Instance);

    /// <summary>The framework's write decorator around a stub handler, logger included.</summary>
    /// <param name="handler">The handler the decorator wraps.</param>
    /// <param name="cache">The cache substrate under test.</param>
    /// <returns>The decorator to exercise.</returns>
    private static CachingCommandDecorator<UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>, Result<InvoiceDTO>> WriteDecorator(
        ICommandHandler<UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>, Result<InvoiceDTO>> handler,
        ICacheService cache) =>
        new(handler, cache, NullLogger<CachingCommandDecorator<UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>, Result<InvoiceDTO>>>.Instance);

    [Fact]
    public async Task Read_IsServedFromTheCache_OnTheSecondCall()
    {
        var cache = new DictionaryCache();
        var handler = new CountingQueryHandler(InvoiceResult());
        var read = ReadDecorator(handler, cache);

        var first = await read.HandleAsync(new GetInvoiceByIdQuery(InvoiceId));
        var second = await read.HandleAsync(new GetInvoiceByIdQuery(InvoiceId));

        first.IsSuccess.Should().BeTrue();
        second.IsSuccess.Should().BeTrue();
        handler.Invocations.Should().Be(1, "the second read is a cache hit and never reaches the handler");
        cache.Keys.Should().ContainSingle().Which.Should().StartWith(
            InvoiceCacheKeys.Prefix,
            "a read stored outside the prefix the commands invalidate could never be evicted");
    }

    [Fact]
    public async Task SuccessfulCommand_EvictsThePrefix_SoTheNextReadMisses()
    {
        var cache = new DictionaryCache();
        var queryHandler = new CountingQueryHandler(InvoiceResult());
        var read = ReadDecorator(queryHandler, cache);
        var write = WriteDecorator(new StubCommandHandler(InvoiceResult()), cache);

        await read.HandleAsync(new GetInvoiceByIdQuery(InvoiceId));
        await read.HandleAsync(new GetInvoiceByIdQuery(InvoiceId));
        queryHandler.Invocations.Should().Be(1, "the cache is warm before the write");

        var written = await write.HandleAsync(UpdateCommand("Still cannot log in"));

        written.IsSuccess.Should().BeTrue();
        cache.Keys.Should().BeEmpty("a successful command evicts everything under its CachePrefix");

        var afterWrite = await read.HandleAsync(new GetInvoiceByIdQuery(InvoiceId));

        afterWrite.IsSuccess.Should().BeTrue();
        queryHandler.Invocations.Should().Be(2, "the read after the write is a miss and re-runs the handler");
    }

    [Fact]
    public async Task FailedCommand_LeavesTheCachedReadInPlace()
    {
        var cache = new DictionaryCache();
        var queryHandler = new CountingQueryHandler(InvoiceResult());
        var read = ReadDecorator(queryHandler, cache);
        var write = WriteDecorator(new StubCommandHandler(Result.Failure<InvoiceDTO>(Error.NotFound)), cache);

        await read.HandleAsync(new GetInvoiceByIdQuery(InvoiceId));

        var written = await write.HandleAsync(UpdateCommand("Still cannot log in"));

        written.IsFailure.Should().BeTrue();
        cache.RemoveByPrefixCalls.Should().Be(0, "a command that persisted nothing must not evict valid entries");

        await read.HandleAsync(new GetInvoiceByIdQuery(InvoiceId));

        queryHandler.Invocations.Should().Be(1, "the entry survived the failed write, so this read is still a hit");
    }

    [Fact]
    public void Discovery_FindsAtLeastEveryCommandTheOldHandListNamed() =>
        DiscoveredCommandTypes().Should().Contain(
            HandListedBeforeDiscovery,
            "discovery replaced a hand-kept list, and must never check fewer commands than that list did");

    [Fact]
    public void TheReadKey_IsUnderTheEntityPrefixTheCommandsEvict()
    {
        // Nothing at compile time ties CachePrefix to CacheKey: the decorator matches them as
        // strings. The commands state no prefix (ICacheInvalidating<Invoice> evicts the entity
        // prefix, and the shared CacheInvalidationConventionTests rule keeps them that way), so the
        // half that can still drift is the read side, which this pins.
        string entityPrefix = EntityCachePrefix.For<Invoice>();

        InvoiceCacheKeys.Prefix.Should().Be(
            entityPrefix,
            "every invoice read is keyed under InvoiceCacheKeys.Prefix, and the commands evict the entity prefix");
        new GetInvoiceByIdQuery(InvoiceId).CacheKey.Should().StartWith(
            entityPrefix,
            "a read stored outside the prefix the commands evict would never be invalidated");
    }

    [Fact]
    public void TheReadKey_NamesItsQuery_SoTwoReadsOfOneInputNeverShareAnEntry() =>
        new GetInvoiceByIdQuery(InvoiceId).CacheKey.Should().Contain(
            nameof(GetInvoiceByIdQuery),
            "a second query over the same id would otherwise be served this one's cached answer");

    [Fact]
    public void EveryInvoiceCommand_EvictsTheInvoiceEntityPrefix()
    {
        // The shared rule checks that each command is on the entity-keyed marker, not WHICH entity it
        // names, and it allow-lists the framework's generic CRUD commands. Both are checked here, and
        // the commands are DISCOVERED, so a new ICacheInvalidating command is checked the day it
        // lands: a module command by its marker, with no instance to build, and a framework command
        // by the default prefix it is constructed with.
        string entityPrefix = EntityCachePrefix.For<Invoice>();
        var frameworkCommands = FrameworkCommandBuilders();

        foreach (var commandType in DiscoveredCommandTypes())
        {
            if (frameworkCommands.TryGetValue(commandType, out var build))
            {
                build().CachePrefix.Should().Be(
                    entityPrefix,
                    $"{commandType.Name} must default to the prefix every invoice read is keyed under");
            }
            else
            {
                commandType.Should().Implement<ICacheInvalidating<Invoice>>(
                    $"{commandType.Name} must name the Invoice aggregate, or it evicts another aggregate's key space and leaves the cached invoice read behind");
            }
        }
    }

    /// <summary>
    /// Every concrete <see cref="ICacheInvalidating"/> command the module can be sent, found two
    /// ways. The module's own commands are the concrete implementers declared in its assemblies. The
    /// generic write side's commands are declared in MMCA.Common and closed over the module's types
    /// by <c>AddEntityCrud</c>, so no module assembly declares them: they are found as the command
    /// type of every command handler the module registers.
    /// </summary>
    /// <returns>The distinct command types, each to be checked.</returns>
    private static IReadOnlyCollection<Type> DiscoveredCommandTypes()
    {
        Assembly[] moduleAssemblies = [typeof(ClassReference).Assembly, typeof(Invoice).Assembly, typeof(InvoiceDTO).Assembly];
        var declared = moduleAssemblies.Distinct().SelectMany(a => a.GetTypes()).Where(IsConcreteCacheInvalidating);

        var services = new ServiceCollection();
        services.AddModuleBillingApplication();
        var handled = services
            .Select(d => d.ServiceType)
            .Where(t => t.IsConstructedGenericType && t.GetGenericTypeDefinition() == typeof(ICommandHandler<,>))
            .Select(t => t.GetGenericArguments()[0])
            .Where(IsConcreteCacheInvalidating);

        return [.. declared.Union(handled)];
    }

    private static bool IsConcreteCacheInvalidating(Type type) =>
        type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false }
        && typeof(ICacheInvalidating).IsAssignableFrom(type);

    /// <summary>
    /// The framework's generic CRUD commands closed over the module's types. They carry a settable
    /// prefix whose default comes from a property initializer, so they are checked through an
    /// instance; every other discovered command is checked by its marker alone.
    /// </summary>
    /// <returns>The builders, keyed by the exact command type each one builds.</returns>
    private static Dictionary<Type, Func<ICacheInvalidating>> FrameworkCommandBuilders() => new()
    {
        [typeof(UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>)] = () => UpdateCommand("Cannot log in"),
        [typeof(DeleteEntityCommand<Invoice, InvoiceIdentifierType>)] = () => new DeleteEntityCommand<Invoice, InvoiceIdentifierType>(InvoiceId),
    };

    private static Result<InvoiceDTO> InvoiceResult() =>
        Result.Success(new InvoiceDTO
        {
            Id = InvoiceId,
            RowVersion = ClientToken,
            Title = "Cannot log in",
            Description = "The login page returns a 500.",
            Status = InvoiceStatus.Open,
            RequesterUserId = 42,
        });

    /// <summary>Counts how often the real handler is reached, which is what a cache hit prevents.</summary>
    private sealed class CountingQueryHandler(Result<InvoiceDTO> result)
        : IQueryHandler<GetInvoiceByIdQuery, Result<InvoiceDTO>>
    {
        public int Invocations { get; private set; }

        public Task<Result<InvoiceDTO>> HandleAsync(
            GetInvoiceByIdQuery query,
            CancellationToken cancellationToken = default)
        {
            Invocations++;
            return Task.FromResult(result);
        }
    }

    /// <summary>Stands in for the persistence-backed command handler, returning a fixed outcome.</summary>
    private sealed class StubCommandHandler(Result<InvoiceDTO> result)
        : ICommandHandler<UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType>, Result<InvoiceDTO>>
    {
        public Task<Result<InvoiceDTO>> HandleAsync(
            UpdateEntityCommand<Invoice, InvoiceUpdateRequest, InvoiceIdentifierType> command,
            CancellationToken cancellationToken = default) => Task.FromResult(result);
    }

    /// <summary>
    /// Substrate-independent cache double. The behavior under test is prefix eviction, which every
    /// <see cref="ICacheService"/> implementation owes regardless of where it stores entries.
    /// </summary>
    private sealed class DictionaryCache : ICacheService
    {
        private readonly Dictionary<string, object> _entries = new(StringComparer.Ordinal);

        public int RemoveByPrefixCalls { get; private set; }

        public IReadOnlyCollection<string> Keys => _entries.Keys.ToArray();

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(_entries.TryGetValue(key, out var value) ? (T)value : default);

        public Task<(bool Found, T? Value)> TryGetAsync<T>(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult<(bool Found, T? Value)>(_entries.TryGetValue(key, out var value) ? (true, (T?)value) : (false, default));

        public Task<T?> GetFromSharedStoreAsync<T>(string key, CancellationToken cancellationToken = default) =>
            GetAsync<T>(key, cancellationToken);

        public async Task<T> GetOrCreateAsync<T>(
            string key,
            Func<CancellationToken, Task<T>> factory,
            TimeSpan? expiration = null,
            CancellationToken cancellationToken = default)
        {
            if (_entries.TryGetValue(key, out var cached))
            {
                return (T)cached;
            }

            T created = await factory(cancellationToken);
            await SetAsync(key, created, expiration, cancellationToken);
            return created;
        }

        public Task SetAsync<T>(
            string key,
            T value,
            TimeSpan? expiration = null,
            CancellationToken cancellationToken = default)
        {
            if (value is not null)
            {
                _entries[key] = value;
            }

            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            _entries.Remove(key);
            return Task.CompletedTask;
        }

        public Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
        {
            RemoveByPrefixCalls++;

            foreach (string key in _entries.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray())
            {
                _entries.Remove(key);
            }

            return Task.CompletedTask;
        }
    }
}
