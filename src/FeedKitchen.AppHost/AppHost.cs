var builder = DistributedApplication.CreateBuilder(args);

var mongo = builder.AddMongoDB("mongo")
                   .WithDataVolume()
                   .WithMongoExpress()
                   .WithLifetime(ContainerLifetime.Persistent);
var database = mongo.AddDatabase("feedkitchen");

var doorman = builder.AddDotnetProject("FeedKitchen-Doorman", "../FeedKitchen.Doorman/FeedKitchen.Doorman.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WithHttpHealthCheck("/health");

builder.AddDotnetProject("FeedKitchen-ManagerPortal", "../FeedKitchen.ManagerPortal/FeedKitchen.ManagerPortal.csproj")
    .WithReference(database)
    .WithEnvironment("Doorman__Authority", doorman.GetEndpoint("https"))
    .WaitFor(database)
    .WaitFor(doorman)
    .WithHttpHealthCheck("/health");

builder.AddDotnetProject("FeedKitchen-ChefPortal", "../FeedKitchen.ChefPortal/FeedKitchen.ChefPortal.csproj")
    .WithReference(database)
    .WithEnvironment("Doorman__Authority", doorman.GetEndpoint("https"))
    .WaitFor(database)
    .WaitFor(doorman)
    .WithHttpHealthCheck("/health");

builder.AddDotnetProject("FeedKitchen-Waiter", "../FeedKitchen.Waiter/FeedKitchen.Waiter.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WaitFor(doorman)
    .WithHttpHealthCheck("/health");

builder.AddDotnetProject("FeedKitchen-Buyer", "../FeedKitchen.Buyer/FeedKitchen.Buyer.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WaitFor(doorman)
    .WithHttpHealthCheck("/health");

await builder.Build().RunAsync();
