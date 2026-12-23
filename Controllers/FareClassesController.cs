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
    public class FareClassesController : ControllerBase
    {
        private readonly GeneralContext _context;

        public FareClassesController(GeneralContext context)
        {
            _context = context;
        }

        // GET: api/FareClasses
        [HttpGet]
        public async Task<ActionResult<IEnumerable<FareClass>>> GetFareClass()
        {
            return await _context.FareClasses.ToListAsync();
        }

        // GET: api/FareClasses/5
        [HttpGet("{id}")]
        public async Task<ActionResult<FareClass>> GetFareClass(int id)
        {
            var fareClass = await _context.FareClasses.FindAsync(id);

            if (fareClass == null)
            {
                return NotFound();
            }

            return fareClass;
        }

        // PUT: api/FareClasses/5
        // To protect from overposting attacks, enable the specific properties you want to bind to, for
        // more details, see https://go.microsoft.com/fwlink/?linkid=2123754.
        [HttpPut("{id}")]
        public async Task<IActionResult> PutFareClass(int id, FareClass fareClass)
        {
            if (id != fareClass.Id)
            {
                return BadRequest();
            }

            if (await _context.FareClasses.AnyAsync(x => x.Name == fareClass.Name && x.Id != id))
            {
                return Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: $"A fare class named '{fareClass.Name}' already exists.");
            }

            _context.Entry(fareClass).State = EntityState.Modified;

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!FareClassExists(id))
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

        // POST: api/FareClasses
        // To protect from overposting attacks, enable the specific properties you want to bind to, for
        // more details, see https://go.microsoft.com/fwlink/?linkid=2123754.
        [HttpPost]
        public async Task<ActionResult<FareClass>> PostFareClass(FareClass fareClass)
        {
            if (await _context.FareClasses.AnyAsync(x => x.Name == fareClass.Name))
            {
                return Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: $"A fare class named '{fareClass.Name}' already exists.");
            }

            _context.FareClasses.Add(fareClass);
            await _context.SaveChangesAsync();

            return CreatedAtAction("GetFareClass", new { id = fareClass.Id }, fareClass);
        }

        // DELETE: api/FareClasses/5
        [HttpDelete("{id}")]
        public async Task<ActionResult<FareClass>> DeleteFareClass(int id)
        {
            var fareClass = await _context.FareClasses.FindAsync(id);
            if (fareClass == null)
            {
                return NotFound();
            }

            var inUse =
                await _context.CommuteLegs.AnyAsync(x => x.FareClassId == id);

            if (inUse)
            {
                return Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Conflict",
                    detail: "This fare class is in use and cannot be deleted.");
            }

            _context.FareClasses.Remove(fareClass);
            await _context.SaveChangesAsync();

            return fareClass;
        }

        private bool FareClassExists(int id)
        {
            return _context.FareClasses.Any(e => e.Id == id);
        }
    }
}
