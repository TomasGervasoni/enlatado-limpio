using Xunit;

// Deshabilitar paralelización completa en los tests para evitar conflictos con SQLite en memoria
[assembly: CollectionBehavior(DisableTestParallelization = true, MaxParallelThreads = 1)]