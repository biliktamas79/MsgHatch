using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>The setup methods of the attachment store (section 4.7, D604, D609).</summary>
public sealed partial class MsgHatchBuilder
{
    /// <summary>
    /// Registers the attachment store as a singleton, with its logging wrapper (D604). The storage packages call it. The
    /// root of the files belongs to the whole system, so the store is not a tenant service.
    /// </summary>
    /// <typeparam name="TStore">The store type.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseAttachmentStore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore>()
        where TStore : class, IAttachmentStore =>
        UseAttachmentStore(static services => ActivatorUtilities.CreateInstance<TStore>(services));

    /// <summary>Registers the attachment store with a factory, for example for a test substitute.</summary>
    /// <param name="factory">The factory of the store.</param>
    /// <param name="setupMethod">The setup method of a storage package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseAttachmentStore(Func<IServiceProvider, IAttachmentStore> factory, string? setupMethod = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(IAttachmentStore), setupMethod ?? nameof(UseAttachmentStore));
        Services.AddSingleton(services => Loggers.Wrap(
            services, factory(services),
            static (services, inner) => new AttachmentStoreLoggingWrapper(
                inner, Loggers.For<AttachmentStoreLoggingWrapper>(services), services.GetRequiredService<TimeProvider>())));
        return this;
    }

    /// <summary>
    /// Selects <see cref="InMemoryAttachmentStore"/>, for tests and demos. It is not durable, and only one process reads its
    /// files.
    /// </summary>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseInMemoryAttachmentStore() =>
        UseAttachmentStore(static services => new InMemoryAttachmentStore(services.GetRequiredService<TimeProvider>()), nameof(UseInMemoryAttachmentStore));

    /// <summary>
    /// Records a content type whose messages can have attachment files (D609), for example <c>Email:InvoiceEmail</c>. The
    /// channel packages call it for each registration with attachments. The startup validation then needs an
    /// <see cref="RetryOptions.Expiry"/> of the content type and an attachment store, and the purge keeps each file until
    /// the longest such expiry and 1 day passed (D608).
    /// </summary>
    /// <param name="contentType">The content type <c>{Channel}:{name}</c>.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder AddAttachmentContentType(string contentType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        Setup.AttachmentContentTypes.Add(contentType);
        return this;
    }
}
