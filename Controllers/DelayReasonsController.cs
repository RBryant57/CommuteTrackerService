using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using CommuteTrackerService.Models;
using CommuteTrackerService.Data;

namespace CommuteTrackerService.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class DelayReasonsController : ControllerBase
    {
        private readonly GeneralContext _context;

        public DelayReasonsController(GeneralContext context)
        {
            _context = context;
        }

        // GET: api/DelayReasons
        [HttpGet]
        public async Task<ActionResult<IEnumerable<DelayReason>>> GetDelayReason()
        {
            return await _context.DelayReasons.ToListAsync();
        }

        // GET: api/DelayReasons/5
        [HttpGet("{id}")]
        public async Task<ActionResult<DelayReason>> GetDelayReason(int id)
        {
            var delayReason = await _context.DelayReasons.FindAsync(id);

            if (delayReason == null)
            {
                return NotFound();
            }

            return delayReason;
        }

        // PUT: api/DelayReasons/5
        // To protect from overposting attacks, enable the specific properties you want to bind to, for
        // more details, see https://go.microsoft.com/fwlink/?linkid=2123754.
        [HttpPut("{id}")]
        public async Task<IActionResult> PutDelayReason(int id, DelayReason delayReason)
        {
            if (id != delayReason.Id)
            {
                return BadRequest();
            }

            if (await _context.DelayReasons.AnyAsync(x => x.Name == delayReason.Name && x.Id != id))
            {
                return Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: $"A delay reason named '{delayReason.Name}' already exists.");
            }

            _context.Entry(delayReason).State = EntityState.Modified;

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!DelayReasonExists(id))
                {
                    return NotFound();
                }
                else
                {
                    throw;
                }
            }

            return NoContent();
        }

        // POST: api/DelayReasons
        // To protect from overposting attacks, enable the specific properties you want to bind to, for
        // more details, see https://go.microsoft.com/fwlink/?linkid=2123754.
        [HttpPost]
        public async Task<ActionResult<DelayReason>> PostDelayReason(DelayReason delayReason)
        {
            if (await _context.DelayReasons.AnyAsync(x => x.Name == delayReason.Name))
            {
                return Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: $"A delay reason named '{delayReason.Name}' already exists.");
            }

            _context.DelayReasons.Add(delayReason);
            await _context.SaveChangesAsync();

            return CreatedAtAction("GetDelayReason", new { id = delayReason.Id }, delayReason);
        }

        // DELETE: api/DelayReasons/5
        [HttpDelete("{id}")]
        public async Task<ActionResult<DelayReason>> DeleteDelayReason(int id)
        {
            var delayReason = await _context.DelayReasons.FindAsync(id);
            if (delayReason == null)
            {
                return NotFound();
            }

            var inUse =
                await _context.CommuteLegs.AnyAsync(x => x.DelayReasonId == id) ||
                await _context.CommuteMultiRoutes.AnyAsync(x => x.Delay == id) ||
                await _context.PassConditions.AnyAsync(x => x.DelayReasonId == id);

            if (inUse)
            {
                return Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: "This delay reason is in use and cannot be deleted.");
            }

            _context.DelayReasons.Remove(delayReason);
            await _context.SaveChangesAsync();

            return delayReason;
        }

        private bool DelayReasonExists(int id)
        {
            return _context.DelayReasons.Any(e => e.Id == id);
        }
    }
}
