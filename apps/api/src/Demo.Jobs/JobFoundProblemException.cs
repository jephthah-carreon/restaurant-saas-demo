namespace Demo.Jobs;

/// <summary>
/// The job did its work and found something wrong. Its run counts as failed, but isn't tried again before the next
/// interval, which would only find the same.
/// </summary>
public class JobFoundProblemException(string message) : Exception(message);
