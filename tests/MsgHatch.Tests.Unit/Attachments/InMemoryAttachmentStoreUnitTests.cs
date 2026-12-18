using MsgHatch.Domain.Attachments;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Tests.Unit.Attachments;

public sealed class InMemoryAttachmentStoreUnitTests() : AttachmentStoreTestsBase<InMemoryAttachmentStore>(new InMemoryAttachmentStore());
