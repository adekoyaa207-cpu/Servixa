using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        npgsqlOptions => npgsqlOptions
            .EnableRetryOnFailure(
                maxRetryCount: 5,
                maxRetryDelay: TimeSpan.FromSeconds(30),
                errorCodesToAdd: null)
            .CommandTimeout(60)  // increase to 60 seconds for Neon cold starts
    ));
builder.Services.AddScoped<ServixaEngine>();

var cloudinaryConfig = builder.Configuration.GetSection("Cloudinary");
var cloudinary = new CloudinaryDotNet.Cloudinary(new CloudinaryDotNet.Account(
    cloudinaryConfig["CloudName"],
    cloudinaryConfig["ApiKey"],
    cloudinaryConfig["ApiSecret"]
));
cloudinary.Api.Secure = true;
builder.Services.AddSingleton(cloudinary);
builder.Services.AddScoped<EmailService>();
builder.Services.AddSession();
builder.Services.AddSignalR();

var app = builder.Build();

app.UseStaticFiles();
app.UseRouting();
app.UseSession();



app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Auth}/{action=Login}/{id?}");
app.MapHub<Servixa.Hubs.ChatHub>("/chatHub");

app.MapControllerRoute(
    name: "resolveDispute",
    pattern: "Admin/ResolveDispute/{id}/{resolution}",
    defaults: new { controller = "Admin", action = "ResolveDispute" });



SeedData(app);



app.Run();

void SeedData(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    // Retry migration in case Neon is cold-starting
    for (int i = 0; i < 3; i++)
    {
        try
        {
            db.Database.Migrate();
            break;
        }
        catch (Exception ex)
        {
            if (i == 2) throw;
            Console.WriteLine($"DB not ready, retrying... ({ex.Message})");
            Thread.Sleep(3000);
        }
    }

    if (!db.Users.Any(u => u.Role == "Admin"))
    {
        db.Users.Add(new User
        {
            Name = "Servixa",
            Email = "admin@servixa.com",
            Password = "servixaadmin",
            Role = "Admin"
        });
        db.SaveChanges();
    }
}