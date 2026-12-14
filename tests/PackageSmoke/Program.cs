using System.Text.Json.Serialization;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Templates.Placeholders;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMsgHatch()
    .AddMessage("OrderShipped", 1, SmokeJson.Default.OrderShipped, static m => m
        .WithEventPayload(static p => p.AsEmail("OrderShipped")));
builder.Build().Run();

[PlaceholderPayload]
public sealed partial record OrderShipped(string OrderId);

[JsonSerializable(typeof(OrderShipped))]
internal sealed partial class SmokeJson : JsonSerializerContext;
