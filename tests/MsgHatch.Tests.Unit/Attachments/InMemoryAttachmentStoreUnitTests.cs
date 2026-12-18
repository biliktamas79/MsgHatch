using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Attachments;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Attachments;

public sealed class InMemoryAttachmentStoreUnitTests : AttachmentStoreTestsBase<InMemoryAttachmentStore>
{
    public InMemoryAttachmentStoreUnitTests()
        : this(TestHost.NewFakeTime())
    {
    }

    private InMemoryAttachmentStoreUnitTests(FakeTimeProvider time)
        : base(new InMemoryAttachmentStore(time), time)
    {
    }
}
