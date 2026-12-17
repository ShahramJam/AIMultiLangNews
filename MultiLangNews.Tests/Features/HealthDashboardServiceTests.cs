using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using MultiLangNews.Common.Localization;
using MultiLangNews.Features.HealthDashboard;
using MultiLangNews.Tests.TestHelpers;
using Xunit;

namespace MultiLangNews.Tests.Features.HealthDashboard;

public sealed class HealthDashboardServiceTests
{
    [Fact]
    public async Task GetSnapshotAsync_AggregatesCategoryCounts_AndReportsHealthy()
    {
        var latestWorld = DateTimeOffset.UtcNow;
        var olderTech = DateTimeOffset.UtcNow.AddHours(-2);

        // Reflect against HealthDashboardService's private CategoryAggregateRow via JSON or dynamic construction
        var rowType = typeof(HealthDashboardService).GetNestedType(
            "CategoryAggregateRow",
            System.Reflection.BindingFlags.NonPublic)!;

        object CreateRow(string? cat, int count, DateTimeOffset? latest) =>
            Activator.CreateInstance(rowType, [cat, count, latest])!;

        var rows = new List<object>
        {
            CreateRow("world", 14, latestWorld),
            CreateRow("technology", 9, olderTech)
        };

        // Use a generic wrapper container that yields typed CategoryAggregateRow instances
        var container = new TypedAggregateContainer(rows);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gemini:ApiKey"] = "configured-key",
                ["Gemini:Model"] = "gemini-3.8-flash",
                ["Gemini:IntervalMinutes"] = "15",
                ["NewsFeeds:0:Url"] = "https://feed1.test",
                ["NewsFeeds:1:Url"] = "https://feed2.test"
            })
            .Build();

        var sut = new HealthDashboardService(container, config);

        var snapshot = await sut.GetSnapshotAsync(TestContext.Current.CancellationToken);

        Assert.True(snapshot.IsHealthy);
        Assert.Null(snapshot.ErrorMessage);
        Assert.Equal(23, snapshot.TotalArticles);
        Assert.Equal(latestWorld, snapshot.LatestArticlePublishedAt);
        Assert.True(snapshot.IsGeminiConfigured);
        Assert.Equal("gemini-3.8-flash", snapshot.GeminiModel);
        Assert.Equal(2, snapshot.ConfiguredFeedCount);
        Assert.Equal(15, snapshot.SyncIntervalMinutes);
        Assert.Equal(EditorialLabels.Categories.Count, snapshot.CategoryCounts.Count);
        Assert.Equal(14, snapshot.CategoryCounts.Single(c => c.Category == "world").Count);
        Assert.Equal(9, snapshot.CategoryCounts.Single(c => c.Category == "technology").Count);
    }

    [Fact]
    public async Task GetSnapshotAsync_ReturnsUnhealthySnapshot_WhenCosmosThrows()
    {
        var container = new FakeArticlesContainer<object>(
            (_, _) => throw new InvalidOperationException("Cosmos connection refused"));

        var config = new ConfigurationBuilder().Build();
        var sut = new HealthDashboardService(container, config);

        var snapshot = await sut.GetSnapshotAsync(TestContext.Current.CancellationToken);

        Assert.False(snapshot.IsHealthy);
        Assert.Equal(0, snapshot.TotalArticles);
        Assert.Null(snapshot.LatestArticlePublishedAt);
        Assert.False(snapshot.IsGeminiConfigured);
        Assert.Contains("Cosmos connection refused", snapshot.ErrorMessage);
    }

    private sealed class TypedAggregateContainer(IReadOnlyList<object> rawRows)
        : Microsoft.Azure.Cosmos.Container
    {
        public override string Id => "Articles";
        public override Microsoft.Azure.Cosmos.Database Database => null!;
        public override Microsoft.Azure.Cosmos.Conflicts Conflicts => null!;
        public override Microsoft.Azure.Cosmos.Scripts.Scripts Scripts => null!;

        public override Microsoft.Azure.Cosmos.FeedIterator<T> GetItemQueryIterator<T>(
            Microsoft.Azure.Cosmos.QueryDefinition queryDefinition,
            string? continuationToken = null,
            Microsoft.Azure.Cosmos.QueryRequestOptions? requestOptions = null)
        {
            var typed = rawRows.Cast<T>().ToList();
            return new SinglePageIterator<T>(typed);
        }

        public override Task<Microsoft.Azure.Cosmos.ItemResponse<T>> CreateItemAsync<T>(T item, Microsoft.Azure.Cosmos.PartitionKey? partitionKey = null, Microsoft.Azure.Cosmos.ItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> CreateItemStreamAsync(System.IO.Stream streamPayload, Microsoft.Azure.Cosmos.PartitionKey partitionKey, Microsoft.Azure.Cosmos.ItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ItemResponse<T>> ReadItemAsync<T>(string id, Microsoft.Azure.Cosmos.PartitionKey partitionKey, Microsoft.Azure.Cosmos.ItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> ReadItemStreamAsync(string id, Microsoft.Azure.Cosmos.PartitionKey partitionKey, Microsoft.Azure.Cosmos.ItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ItemResponse<T>> UpsertItemAsync<T>(T item, Microsoft.Azure.Cosmos.PartitionKey? partitionKey = null, Microsoft.Azure.Cosmos.ItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> UpsertItemStreamAsync(System.IO.Stream streamPayload, Microsoft.Azure.Cosmos.PartitionKey partitionKey, Microsoft.Azure.Cosmos.ItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ItemResponse<T>> ReplaceItemAsync<T>(T item, string id, Microsoft.Azure.Cosmos.PartitionKey? partitionKey = null, Microsoft.Azure.Cosmos.ItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> ReplaceItemStreamAsync(System.IO.Stream streamPayload, string id, Microsoft.Azure.Cosmos.PartitionKey partitionKey, Microsoft.Azure.Cosmos.ItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ItemResponse<T>> PatchItemAsync<T>(string id, Microsoft.Azure.Cosmos.PartitionKey partitionKey, IReadOnlyList<Microsoft.Azure.Cosmos.PatchOperation> patchOperations, Microsoft.Azure.Cosmos.PatchItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> PatchItemStreamAsync(string id, Microsoft.Azure.Cosmos.PartitionKey partitionKey, IReadOnlyList<Microsoft.Azure.Cosmos.PatchOperation> patchOperations, Microsoft.Azure.Cosmos.PatchItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ItemResponse<T>> DeleteItemAsync<T>(string id, Microsoft.Azure.Cosmos.PartitionKey partitionKey, Microsoft.Azure.Cosmos.ItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> DeleteItemStreamAsync(string id, Microsoft.Azure.Cosmos.PartitionKey partitionKey, Microsoft.Azure.Cosmos.ItemRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> DeleteAllItemsByPartitionKeyStreamAsync(Microsoft.Azure.Cosmos.PartitionKey partitionKey, Microsoft.Azure.Cosmos.RequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.FeedIterator GetItemQueryStreamIterator(Microsoft.Azure.Cosmos.QueryDefinition queryDefinition, string? continuationToken = null, Microsoft.Azure.Cosmos.QueryRequestOptions? requestOptions = null) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.FeedIterator<T> GetItemQueryIterator<T>(string? queryText = null, string? continuationToken = null, Microsoft.Azure.Cosmos.QueryRequestOptions? requestOptions = null) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.FeedIterator GetItemQueryStreamIterator(string? queryText = null, string? continuationToken = null, Microsoft.Azure.Cosmos.QueryRequestOptions? requestOptions = null) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.FeedIterator<T> GetItemQueryIterator<T>(Microsoft.Azure.Cosmos.FeedRange feedRange, Microsoft.Azure.Cosmos.QueryDefinition queryDefinition, string? continuationToken = null, Microsoft.Azure.Cosmos.QueryRequestOptions? requestOptions = null) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.FeedIterator GetItemQueryStreamIterator(Microsoft.Azure.Cosmos.FeedRange feedRange, Microsoft.Azure.Cosmos.QueryDefinition queryDefinition, string? continuationToken = null, Microsoft.Azure.Cosmos.QueryRequestOptions? requestOptions = null) => throw new NotImplementedException();
        public override IOrderedQueryable<T> GetItemLinqQueryable<T>(bool allowSynchronousQueryExecution = false, string? continuationToken = null, Microsoft.Azure.Cosmos.QueryRequestOptions? requestOptions = null, Microsoft.Azure.Cosmos.CosmosLinqSerializerOptions? linqSerializerOptions = null) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.ChangeFeedProcessorBuilder GetChangeFeedProcessorBuilder<T>(string processorName, ChangesHandler<T> onChangesDelegate) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.ChangeFeedProcessorBuilder GetChangeFeedProcessorBuilder(string processorName, ChangeFeedStreamHandler onChangesDelegate) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.ChangeFeedProcessorBuilder GetChangeFeedProcessorBuilder<T>(string processorName, ChangeFeedHandler<T> onChangesDelegate) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.ChangeFeedProcessorBuilder GetChangeFeedProcessorBuilderWithManualCheckpoint<T>(string processorName, ChangeFeedHandlerWithManualCheckpoint<T> onChangesDelegate) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.ChangeFeedProcessorBuilder GetChangeFeedProcessorBuilderWithManualCheckpoint(string processorName, ChangeFeedStreamHandlerWithManualCheckpoint onChangesDelegate) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.ChangeFeedProcessorBuilder GetChangeFeedEstimatorBuilder(string processorName, ChangesEstimationHandler estimationDelegate, TimeSpan? estimationPeriod = null) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.ChangeFeedEstimator GetChangeFeedEstimator(string processorName, Microsoft.Azure.Cosmos.Container leaseContainer) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.TransactionalBatch CreateTransactionalBatch(Microsoft.Azure.Cosmos.PartitionKey partitionKey) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.FeedIterator<T> GetChangeFeedIterator<T>(Microsoft.Azure.Cosmos.ChangeFeedStartFrom changeFeedStartFrom, Microsoft.Azure.Cosmos.ChangeFeedMode changeFeedMode, Microsoft.Azure.Cosmos.ChangeFeedRequestOptions? changeFeedRequestOptions = null) => throw new NotImplementedException();
        public override Microsoft.Azure.Cosmos.FeedIterator GetChangeFeedStreamIterator(Microsoft.Azure.Cosmos.ChangeFeedStartFrom changeFeedStartFrom, Microsoft.Azure.Cosmos.ChangeFeedMode changeFeedMode, Microsoft.Azure.Cosmos.ChangeFeedRequestOptions? changeFeedRequestOptions = null) => throw new NotImplementedException();
        public override Task<IReadOnlyList<Microsoft.Azure.Cosmos.FeedRange>> GetFeedRangesAsync(System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.FeedResponse<T>> ReadManyItemsAsync<T>(IReadOnlyList<(string id, Microsoft.Azure.Cosmos.PartitionKey partitionKey)> items, Microsoft.Azure.Cosmos.ReadManyRequestOptions? readManyRequestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> ReadManyItemsStreamAsync(IReadOnlyList<(string id, Microsoft.Azure.Cosmos.PartitionKey partitionKey)> items, Microsoft.Azure.Cosmos.ReadManyRequestOptions? readManyRequestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ContainerResponse> ReadContainerAsync(Microsoft.Azure.Cosmos.ContainerRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> ReadContainerStreamAsync(Microsoft.Azure.Cosmos.ContainerRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ContainerResponse> ReplaceContainerAsync(Microsoft.Azure.Cosmos.ContainerProperties containerProperties, Microsoft.Azure.Cosmos.ContainerRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> ReplaceContainerStreamAsync(Microsoft.Azure.Cosmos.ContainerProperties containerProperties, Microsoft.Azure.Cosmos.ContainerRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ContainerResponse> DeleteContainerAsync(Microsoft.Azure.Cosmos.ContainerRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ResponseMessage> DeleteContainerStreamAsync(Microsoft.Azure.Cosmos.ContainerRequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<int?> ReadThroughputAsync(System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ThroughputResponse> ReadThroughputAsync(Microsoft.Azure.Cosmos.RequestOptions requestOptions, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ThroughputResponse> ReplaceThroughputAsync(int throughput, Microsoft.Azure.Cosmos.RequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public override Task<Microsoft.Azure.Cosmos.ThroughputResponse> ReplaceThroughputAsync(Microsoft.Azure.Cosmos.ThroughputProperties throughputProperties, Microsoft.Azure.Cosmos.RequestOptions? requestOptions = null, System.Threading.CancellationToken cancellationToken = default) => throw new NotImplementedException();

        private sealed class SinglePageIterator<T>(IReadOnlyList<T> results) : Microsoft.Azure.Cosmos.FeedIterator<T>
        {
            private bool _hasMore = true;
            public override bool HasMoreResults => _hasMore;

            public override Task<Microsoft.Azure.Cosmos.FeedResponse<T>> ReadNextAsync(System.Threading.CancellationToken cancellationToken = default)
            {
                _hasMore = false;
                Microsoft.Azure.Cosmos.FeedResponse<T> page = new SinglePageResponse<T>(results);
                return Task.FromResult(page);
            }
        }

        private sealed class SinglePageResponse<T>(IReadOnlyList<T> results) : Microsoft.Azure.Cosmos.FeedResponse<T>
        {
            public override string ContinuationToken => string.Empty;
            public override int Count => results.Count;
            public override string IndexMetrics => string.Empty;
            public override Microsoft.Azure.Cosmos.Headers Headers => [];
            public override IEnumerable<T> Resource => results;
            public override System.Net.HttpStatusCode StatusCode => System.Net.HttpStatusCode.OK;
            public override Microsoft.Azure.Cosmos.CosmosDiagnostics Diagnostics => null!;
            public override double RequestCharge => 1.0;
            public override string ActivityId => "test-activity";
            public override string ETag => string.Empty;
            public override IEnumerator<T> GetEnumerator() => results.GetEnumerator();
        }
    }
}
