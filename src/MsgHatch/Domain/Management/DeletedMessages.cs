namespace MsgHatch.Domain.Management;

/// <summary>The numbers of the messages and the files that a test data delete or a purge deleted (section 4.19).</summary>
/// <param name="InboxMessages">The number of deleted received messages.</param>
/// <param name="OutboxMessages">The number of deleted outgoing messages.</param>
/// <param name="AttachmentDays">The number of deleted day folders of the attachment store (D608). A test data delete deletes none.</param>
/// <param name="StaticVersions">The number of deleted static versions of the attachment store (D616). A test data delete deletes none.</param>
public readonly record struct DeletedMessages(int InboxMessages, int OutboxMessages, int AttachmentDays = 0, int StaticVersions = 0);
