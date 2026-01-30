namespace Madden.API.Models;
public class ScheduleRoot 
{
    public List<Dictionary<string, ScheduleGame>> Reg { get; set; } = new();
}

//Represents each game in the schedule
public class ScheduleGame 
{
    public int AwayScore { get; set; }
    public long AwayTeamId { get; set; }

    public int HomeScore { get; set; }
    public long HomeTeamId { get; set; }

    public bool IsGameOfTheWeek { get; set; }
    public long ScheduleId { get; set; }

    public int SeasonIndex { get; set; }
    public int StageIndex { get; set; }
    public int Status { get; set; }
    public int WeekIndex { get; set; }
}
