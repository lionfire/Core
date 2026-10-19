using Xunit;

// The singletons under test are process-wide.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
