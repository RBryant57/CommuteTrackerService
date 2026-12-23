using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using CommuteTrackerService.Models;
using CommuteTrackerService.Data;

namespace CommuteTrackerService.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CommutesController : ControllerBase
    {
        private readonly GeneralContext _context;

        public CommutesController(GeneralContext context)
        {
            _context = context;
        }

        // GET: api/Commutes
        [HttpGet]
        public async Task<ActionResult<IEnumerable<Commute>>> GetCommute()
        {
            return await _context.Commutes.Include(c => c.CommuteLegs).ToListAsync();
        }

        // GET: api/Commutes/5
        [HttpGet("{id}")]
        public async Task<ActionResult<Commute>> GetCommute(int id)
        {
            var commute = await _context.Commutes.Include(c => c.CommuteLegs).Where(c => c.Id == id).FirstOrDefaultAsync();

            if (commute == null)
            {
                return NotFound();
            }

            return commute;
        }

        // PUT: api/Commutes/5
        // To protect from overposting attacks, enable the specific properties you want to bind to, for
        // more details, see https://go.microsoft.com/fwlink/?linkid=2123754.
        // [HttpPut("{id}")]
        // public async Task<IActionResult> PutCommute(int id, Commute commute)
        // {
        //     if (id != commute.Id)
        //     {
        //         return BadRequest();
        //     }

        //     _context.Entry(commute).State = EntityState.Modified;

        //     try
        //     {
        //         await _context.SaveChangesAsync();
        //     }
        //     catch (DbUpdateConcurrencyException)
        //     {
        //         if (!CommuteExists(id))
        //         {
        //             return NotFound();
        //         }
        //         else
        //         {
        //             throw;
        //         }
        //     }

        //     return NoContent();
        // }

        // POST: api/Commutes
        // Creates a commute from all of its legs in one request. The commute and its legs are saved
        // in a single transaction, so a failure leaves nothing behind.
        // Start time, end time, destination and notes come from the legs; delay is the sum of theirs.
        [HttpPost]
        public async Task<ActionResult<Commute>> PostCommute([FromBody] NewCommute request)
        {
            if (request?.Legs == null || request.Legs.Count == 0)
            {
                return BadRequest("A commute needs at least one leg.");
            }

            if (request.Legs.Any(l => l == null || l.Id != 0 || l.CommuteId.HasValue))
            {
                return BadRequest("Legs must be new: they cannot have an id or already belong to a commute.");
            }

            var legs = request.Legs.OrderBy(l => l.StartTime).ToList();
            var commute = new Commute
            {
                StartTime = legs.First().StartTime,
                EndTime = legs.Last().EndTime,
                DestinationId = legs.First().DestinationId,
                DelaySeconds = legs.Sum(l => l.DelaySeconds),
                Notes = legs.First().Notes,
                CommuteLegs = legs
            };

            _context.Commutes.Add(commute);
            await _context.SaveChangesAsync();

            return CreatedAtAction("GetCommute", new { id = commute.Id }, commute);
        }

        // DELETE: api/Commutes/5
        [HttpDelete("{id}")]
        public async Task<ActionResult<Commute>> DeleteCommute(int id)
        {
            return NotFound();
            var commute = await _context.Commutes.FindAsync(id);
            if (commute == null)
            {
                return NotFound();
            }

            _context.Commutes.Remove(commute);
            await _context.SaveChangesAsync();

            return commute;
        }

        private bool CommuteExists(int id)
        {
            return _context.Commutes.Any(e => e.Id == id);
        }
    }
}
