using System.Collections.Generic;

namespace CommuteTrackerService.Models
{
    /// <summary>
    /// Request body for POST api/Commutes: every leg of one commute, sent together.
    /// </summary>
    public class NewCommute
    {
        public List<CommuteLeg> Legs { get; set; }
    }
}
