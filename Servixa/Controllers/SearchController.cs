using Microsoft.AspNetCore.Mvc;
using Servixa.Models.Data;

namespace Servixa.Controllers
{
    public class SearchController : BaseController
    {
        private readonly AppDbContext _context;

        public SearchController(AppDbContext context) : base(context)
        {
            _context = context;
        }

        public IActionResult Index(string q, double? lat = null, double? lng = null)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var users = new List<User>();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var terms = q.ToLower().Split(' ',
                    StringSplitOptions.RemoveEmptyEntries).ToList();

                // Check if query starts with @ — username search
                if (q.StartsWith("@"))
                {
                    var handle = q.Substring(1).ToLower();
                    users = _context.Users
                        .Where(u => u.Username.ToLower().Contains(handle))
                        .Take(20)
                        .ToList();
                }
                else
                {
                    users = _context.Users
                        .Where(u => !u.IsBanned && !u.IsSuspended)
                        .ToList()
                        .Where(u =>
                        {
                            var skillMatch = terms.Any(t =>
                                u.Skill.ToLower().Contains(t) ||
                                u.Name.ToLower().Contains(t) ||
                                u.Username.ToLower().Contains(t));

                            var locationTerms = terms.Where(t =>
                                !u.Skill.ToLower().Contains(t) &&
                                !u.Name.ToLower().Contains(t) &&
                                !u.Username.ToLower().Contains(t)).ToList();

                            if (!locationTerms.Any())
                                return skillMatch;

                            var locationMatch = locationTerms.Any(t =>
                                u.State.ToLower().Contains(t) ||
                                u.LGA.ToLower().Contains(t) ||
                                u.Area.ToLower().Contains(t));

                            return skillMatch && locationMatch;
                        })
                        .Take(20)
                        .ToList();
                }
            }
            else if (lat.HasValue && lng.HasValue)
            {
                // Near me — find artisans with location set, sorted by distance
                users = _context.Users
                    .Where(u => u.Role == "Artisan" &&
                                !u.IsBanned &&
                                !u.IsSuspended &&
                                u.Latitude != null &&
                                u.Longitude != null)
                    .ToList()
                    .Select(u => new
                    {
                        User = u,
                        Distance = GetDistance(lat.Value, lng.Value,
                            u.Latitude!.Value, u.Longitude!.Value)
                    })
                    .OrderBy(x => x.Distance)
                    .Take(20)
                    .Select(x => x.User)
                    .ToList();
            }

            ViewBag.Query = q;
            ViewBag.Lat = lat;
            ViewBag.Lng = lng;
            return View(users);
        }

        [HttpPost]
        public IActionResult UpdateLocation(double latitude, double longitude,
            string locationName)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var user = _context.Users.Find(userId);
            if (user == null) return NotFound();

            user.Latitude = latitude;
            user.Longitude = longitude;
            user.LocationName = locationName;
            _context.SaveChanges();

            return Json(new { success = true });
        }

        // Haversine formula — distance in km
        private static double GetDistance(double lat1, double lon1,
            double lat2, double lon2)
        {
            const double R = 6371;
            var dLat = ToRad(lat2 - lat1);
            var dLon = ToRad(lon2 - lon1);
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) *
                    Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }

        private static double ToRad(double deg) => deg * Math.PI / 180;
    }
}