using Madden.API.Services;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpClient<DiscordService>();

builder.Services.AddSingleton<ScheduleService>();
builder.Services.AddSingleton<MaddenJsonService>();

builder.Services.AddControllers();

// OpenAPI / Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    // default API doc
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Madden API", Version = "v1" });
    // add a doc matching the name the UI is asking for
    options.SwaggerDoc("KitchenSinkLeague", new OpenApiInfo { Title = "KitchenSinkLeague", Version = "v1" });
});

builder.Services.AddOpenApi();

var app = builder.Build();

// Enable Swagger UI
app.UseSwagger();

// Expose both the default and the KitchenSinkLeague document so UI won't 404
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Madden API V1");
    c.SwaggerEndpoint("/swagger/KitchenSinkLeague/swagger.json", "KitchenSinkLeague");
    c.RoutePrefix = "swagger";
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
