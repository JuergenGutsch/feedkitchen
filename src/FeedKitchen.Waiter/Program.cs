using FeedKitchen.Entities.Models;
using FeedKitchen.Repositories;
using FeedKitchen.Waiter.OutputFormatters;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;


var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddSwaggerGen();

builder.Services.AddControllers()
    .AddMvcOptions(options =>
    {
        options.OutputFormatters.Add(new Rss2OutputFormatter());
        options.FormatterMappings.SetMediaTypeMappingForFormat(
            "rss2", MediaTypeHeaderValue.Parse("application/rss+xml"));

        options.OutputFormatters.Add(new Atom1OutputFormatter());
        options.FormatterMappings.SetMediaTypeMappingForFormat(
            "atom1", MediaTypeHeaderValue.Parse("application/atom+xml"));
    });

builder.Services.Configure<KestrelServerOptions>(options =>
{
    options.AllowSynchronousIO = true;
});

builder.AddMongoDbContext<FeedKitchenDbContext>("feedkitchen");
builder.AddMongoDBClient("feedkitchen");
builder.Services.AddRecipeQueries();

var app = builder.Build();

await app.Services.CatchUpRecipes();

app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "FeedKitchen.MenuWaiter v1"));
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthorization();

app.MapControllers();

app.Run();