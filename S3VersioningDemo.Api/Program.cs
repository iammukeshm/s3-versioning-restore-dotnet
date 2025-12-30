using Amazon;
using Amazon.S3;
using Amazon.S3.Model;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

var region = builder.Configuration["AWS:Region"] ?? "us-east-1";
var bucketName = builder.Configuration["AWS:BucketName"] ?? "my-versioned-bucket-demo";

builder.Services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(RegionEndpoint.GetBySystemName(region)));

var app = builder.Build();

app.MapOpenApi();
app.MapScalarApiReference();

app.MapGet("/", () => Results.Ok("S3 Versioning Demo API"));

// Upload a file (creates a new version if object exists)
app.MapPost("/files/{key}", async (string key, IFormFile file, IAmazonS3 s3) =>
{
    using var stream = file.OpenReadStream();

    var request = new PutObjectRequest
    {
        BucketName = bucketName,
        Key = key,
        InputStream = stream,
        ContentType = file.ContentType
    };

    var response = await s3.PutObjectAsync(request);

    return Results.Ok(new
    {
        Message = "File uploaded successfully",
        Key = key,
        VersionId = response.VersionId
    });
}).DisableAntiforgery();

// List all versions of an object (including delete markers)
app.MapGet("/files/{key}/versions", async (string key, IAmazonS3 s3) =>
{
    var request = new ListVersionsRequest
    {
        BucketName = bucketName,
        Prefix = key
    };

    var response = await s3.ListVersionsAsync(request);

    // S3ObjectVersion includes both regular versions and delete markers
    // The IsDeleteMarker property indicates if it's a delete marker
    var allVersions = response.Versions
        .Where(v => v.Key == key)
        .OrderByDescending(v => v.LastModified)
        .Select(v => new
        {
            v.VersionId,
            v.IsLatest,
            v.LastModified,
            Size = (v.IsDeleteMarker == true) ? 0L : v.Size,
            IsDeleteMarker = v.IsDeleteMarker ?? false
        })
        .ToList();

    return Results.Ok(new
    {
        Key = key,
        TotalVersions = allVersions.Count,
        Versions = allVersions
    });
});

// Download a specific version
app.MapGet("/files/{key}/versions/{versionId}", async (string key, string versionId, IAmazonS3 s3) =>
{
    try
    {
        var request = new GetObjectRequest
        {
            BucketName = bucketName,
            Key = key,
            VersionId = versionId
        };

        var response = await s3.GetObjectAsync(request);

        return Results.Stream(response.ResponseStream, response.Headers.ContentType, key);
    }
    catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
    {
        return Results.NotFound(new { Message = "Version not found", Key = key, VersionId = versionId });
    }
});

// Download the latest version
app.MapGet("/files/{key}", async (string key, IAmazonS3 s3) =>
{
    try
    {
        var request = new GetObjectRequest
        {
            BucketName = bucketName,
            Key = key
        };

        var response = await s3.GetObjectAsync(request);

        return Results.Stream(response.ResponseStream, response.Headers.ContentType, key);
    }
    catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
    {
        return Results.NotFound(new { Message = "File not found or deleted", Key = key });
    }
});

// Soft delete (adds delete marker)
app.MapDelete("/files/{key}", async (string key, IAmazonS3 s3) =>
{
    var request = new DeleteObjectRequest
    {
        BucketName = bucketName,
        Key = key
    };

    var response = await s3.DeleteObjectAsync(request);

    return Results.Ok(new
    {
        Message = "Delete marker added (file hidden but not permanently deleted)",
        Key = key,
        DeleteMarkerVersionId = response.VersionId
    });
});

// Restore a previous version (copies old version to become the new latest)
app.MapPost("/files/{key}/restore/{versionId}", async (string key, string versionId, IAmazonS3 s3) =>
{
    var copyRequest = new CopyObjectRequest
    {
        SourceBucket = bucketName,
        SourceKey = key,
        SourceVersionId = versionId,
        DestinationBucket = bucketName,
        DestinationKey = key
    };

    var response = await s3.CopyObjectAsync(copyRequest);

    return Results.Ok(new
    {
        Message = "Version restored successfully",
        Key = key,
        RestoredFromVersionId = versionId,
        NewVersionId = response.VersionId
    });
});

// Recover a deleted file (removes the delete marker)
app.MapPost("/files/{key}/recover", async (string key, IAmazonS3 s3) =>
{
    // Find the delete marker
    var listRequest = new ListVersionsRequest
    {
        BucketName = bucketName,
        Prefix = key
    };

    var listResponse = await s3.ListVersionsAsync(listRequest);

    // Find the latest delete marker for this key
    var deleteMarker = listResponse.Versions
        .FirstOrDefault(v => v.Key == key && v.IsLatest == true && v.IsDeleteMarker == true);

    if (deleteMarker == null)
    {
        return Results.BadRequest(new { Message = "No delete marker found - file is not deleted", Key = key });
    }

    // Delete the delete marker to restore the object
    var deleteRequest = new DeleteObjectRequest
    {
        BucketName = bucketName,
        Key = key,
        VersionId = deleteMarker.VersionId
    };

    await s3.DeleteObjectAsync(deleteRequest);

    return Results.Ok(new
    {
        Message = "File recovered successfully",
        Key = key,
        RemovedDeleteMarkerVersionId = deleteMarker.VersionId
    });
});

// Permanently delete a specific version
app.MapDelete("/files/{key}/versions/{versionId}", async (string key, string versionId, IAmazonS3 s3) =>
{
    var request = new DeleteObjectRequest
    {
        BucketName = bucketName,
        Key = key,
        VersionId = versionId
    };

    await s3.DeleteObjectAsync(request);

    return Results.Ok(new
    {
        Message = "Version permanently deleted",
        Key = key,
        DeletedVersionId = versionId
    });
});

// Permanently delete ALL versions of an object
app.MapDelete("/files/{key}/all-versions", async (string key, IAmazonS3 s3) =>
{
    var listRequest = new ListVersionsRequest
    {
        BucketName = bucketName,
        Prefix = key
    };

    var listResponse = await s3.ListVersionsAsync(listRequest);

    // Get all versions (including delete markers) for this specific key
    var objectsToDelete = listResponse.Versions
        .Where(v => v.Key == key)
        .Select(v => new KeyVersion { Key = v.Key, VersionId = v.VersionId })
        .ToList();

    if (objectsToDelete.Count == 0)
    {
        return Results.NotFound(new { Message = "No versions found", Key = key });
    }

    var deleteRequest = new DeleteObjectsRequest
    {
        BucketName = bucketName,
        Objects = objectsToDelete
    };

    var response = await s3.DeleteObjectsAsync(deleteRequest);

    return Results.Ok(new
    {
        Message = "All versions permanently deleted",
        Key = key,
        DeletedCount = response.DeletedObjects.Count
    });
});

app.Run();
