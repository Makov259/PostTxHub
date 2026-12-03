using Microsoft.EntityFrameworkCore;
using PostTxHub.Messaging;
using PostTxHub.Worker;
using PostTxHub.Worker.Persistence;
using PostTxHub.Worker.Publishing;
using RabbitMQ.Client;



var builder = Host.CreateApplicationBuilder(args);

var rabbitOptions = builder.Configuration
                        .GetSection(RabbitMqOptions.SectionName)
                        .Get<RabbitMqOptions>()
                    ?? throw new InvalidOperationException("Missing 'RabbitMq' configuration section.");

var factory = new ConnectionFactory
{
    HostName = rabbitOptions.HostName,
    Port = rabbitOptions.Port,
    UserName = rabbitOptions.UserName,
    Password = rabbitOptions.Password,
    ClientProvidedName = "posttxhub-worker"
};

var rabbitConnection = await factory.CreateConnectionAsync();
builder.Services.AddSingleton(rabbitConnection);

await using (var setupChannel = await rabbitConnection.CreateChannelAsync())
{
    await RabbitMqTopology.DeclareAsync(setupChannel);
}

var postgres = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("Missing 'Postgres' configuration section.");
builder.Services.AddDbContext<PostTxHubDbContext>(options => options.UseNpgsql(postgres)); 
builder.Services.AddHostedService<TransactionConsumer>();
builder.Services.AddHostedService<OutboxRelay>();
builder.Services.AddSingleton<IOutboxMessagePublisher, RabbitMqOutboxMessagePublisher>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PostTxHubDbContext>();
    await db.Database.MigrateAsync();
}

await app.RunAsync();

