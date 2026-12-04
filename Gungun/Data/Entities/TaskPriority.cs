namespace Gungun.Data.Entities;

/// <summary>
/// Four levels, numbered so that sorting ascending puts the most urgent first and the database column
/// stays a plain integer. The numbers are part of the schema: do not renumber them.
/// </summary>
public enum TaskPriority
{
    Immediate = 0,
    High = 1,
    Medium = 2,
    Low = 3,
}
