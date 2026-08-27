using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace Contoso.Dataverse.Plugins
{
    /// <summary>
    /// Resolves the "real" category/role for a given resource by querying a
    /// related many-to-many-style assignment table, prioritizing any record
    /// explicitly flagged as the default assignment.
    ///
    /// Generalized pattern: a resource can be linked to multiple categories
    /// via an assignment entity; when the primary/default category on the
    /// parent record doesn't have a valid rate, this resolver looks up what
    /// the resource's *actual* assigned category should be instead.
    /// </summary>
    public static class CategoryFallbackResolver
    {
        private const string AssignmentEntityLogicalName = "new_resourcecategoryassignment";
        private const string ResourceField = "new_resourceid";
        private const string CategoryField = "new_categoryid";
        private const string IsDefaultField = "new_isdefault";

        public static EntityReference ResolveDefaultCategoryForResource(
            IOrganizationService service,
            ITracingService tracing,
            EntityReference resourceRef)
        {
            if (resourceRef == null)
            {
                tracing.Trace("[CategoryFallbackResolver] No resource reference provided — cannot resolve fallback.");
                return null;
            }

            var query = new QueryExpression(AssignmentEntityLogicalName)
            {
                ColumnSet = new ColumnSet(CategoryField, IsDefaultField),
                Criteria = new FilterExpression(LogicalOperator.And)
                {
                    Conditions =
                    {
                        new ConditionExpression(ResourceField, ConditionOperator.Equal, resourceRef.Id)
                    }
                },
                Orders =
                {
                    // Prioritize rows flagged as the default assignment.
                    new OrderExpression(IsDefaultField, OrderType.Descending)
                }
            };

            EntityCollection results = service.RetrieveMultiple(query);

            tracing.Trace($"[CategoryFallbackResolver] Assignment rows found: {results.Entities.Count}");

            if (results.Entities.Count == 0)
            {
                return null;
            }

            var best = results.Entities[0];
            var resolvedCategory = best.GetAttributeValue<EntityReference>(CategoryField);

            if (resolvedCategory != null)
            {
                tracing.Trace($"[CategoryFallbackResolver] Resolved category: {resolvedCategory.Id}");
            }

            return resolvedCategory;
        }
    }

    /// <summary>
    /// Looks up the configured rate for a given category from a price-list-style
    /// entity. Returns null if no active rate row exists.
    /// </summary>
    public static class RatePriceListResolver
    {
        private const string RateEntityLogicalName = "new_categoryrate";
        private const string CategoryField = "new_categoryid";
        private const string RateField = "new_rate";

        public static decimal? GetRateForCategory(
            IOrganizationService service,
            ITracingService tracing,
            EntityReference categoryRef)
        {
            if (categoryRef == null)
            {
                return null;
            }

            var query = new QueryExpression(RateEntityLogicalName)
            {
                ColumnSet = new ColumnSet(RateField),
                Criteria = new FilterExpression(LogicalOperator.And)
                {
                    Conditions =
                    {
                        new ConditionExpression(CategoryField, ConditionOperator.Equal, categoryRef.Id)
                    }
                },
                TopCount = 1
            };

            EntityCollection results = service.RetrieveMultiple(query);

            if (results.Entities.Count == 0)
            {
                tracing.Trace($"[RatePriceListResolver] No rate row found for category {categoryRef.Id}.");
                return null;
            }

            var rate = results.Entities[0].GetAttributeValue<decimal?>(RateField);
            tracing.Trace($"[RatePriceListResolver] Rate for category {categoryRef.Id}: {rate}");
            return rate;
        }
    }
}
