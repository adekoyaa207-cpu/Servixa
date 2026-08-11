using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));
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

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Auth}/{action=Login}/{id?}");

SeedData(app);



app.Run();

void SeedData(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    if (!db.Users.Any(u => u.Role == "Admin"))
    {
        db.Users.Add(new User
        {
            Name = "SuperAdmin",
            Email = "admin@servixa.com",
            Password = "admin123",
            Role = "Admin"
        });
        db.SaveChanges();
    }
}