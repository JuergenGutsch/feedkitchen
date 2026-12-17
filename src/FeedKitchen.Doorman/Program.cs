// Copyright (c) Duende Software. All rights reserved.
// See LICENSE in the project root for license information.


using Duende.IdentityServer;
using FeedKitchen.Doorman;
using FeedKitchen.Doorman.Storage;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.AddMongoDBClient("feedkitchen");
builder.Services.AddSingleton<MongoUserStore>();
builder.Services.AddTransient<DoormanSeeder>();

builder.Services.AddControllersWithViews();

builder.Services.AddIdentityServer(options =>
{
    options.Events.RaiseErrorEvents = true;
    options.Events.RaiseInformationEvents = true;
    options.Events.RaiseFailureEvents = true;
    options.Events.RaiseSuccessEvents = true;

    // see https://docs.duendesoftware.com/identityserver/v5/fundamentals/resources/
    options.EmitStaticAudienceClaim = true;
})
    .AddClientStore<MongoClientStore>()
    .AddResourceStore<MongoResourceStore>()
    .AddPersistedGrantStore<MongoPersistedGrantStore>()
    .AddSigningKeyStore<MongoSigningKeyStore>()
    .AddProfileService<MongoProfileService>();

builder.Services.AddAuthentication()
    .AddGoogle(options =>
    {
        options.SignInScheme = IdentityServerConstants.ExternalCookieAuthenticationScheme;

        // register your IdentityServer with Google at https://console.developers.google.com
        // enable the Google+ API
        // set the redirect URI to https://localhost:5001/signin-google
        options.ClientId = "copy client ID from Google here";
        options.ClientSecret = "copy client secret from Google here";
    });

var app = builder.Build();

// add the default clients, resources and demo users that are missing in the database
await app.Services.GetRequiredService<DoormanSeeder>().SeedAsync();

app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

app.UseStaticFiles();

app.UseRouting();

app.UseIdentityServer();

app.UseAuthorization();

app.MapDefaultControllerRoute();

app.Run();