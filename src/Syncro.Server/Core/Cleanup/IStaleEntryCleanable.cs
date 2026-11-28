namespace Syncro.Server.Core.Cleanup;

internal interface IStaleEntryCleanable
{
    int RemoveStaleEntries(TimeSpan maxAge);
}
