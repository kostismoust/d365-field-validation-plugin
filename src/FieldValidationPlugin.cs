using System;
using Microsoft.Xrm.Sdk;

namespace Contoso.Dataverse.Plugins
{
    /// <summary>
    /// Server-side validation plugin for a generic "entry" entity.
    ///
    /// Validation 1: blocks Create/Update if a required parent/related
    ///               lookup field is missing.
    /// Validation 2: ensures the resolved category/role for the record has
    ///               a valid configured rate. If not, attempts a fallback
    ///               resolution via a related assignment table before
    ///               blocking, and auto-corrects the stored category when
    ///               the fallback succeeds.
    ///
    /// Registered on:
    ///   - Create, PreOperation, Synchronous
    ///   - Update, PreOperation, Synchronous (with PreImage + attribute filtering)
    /// </summary>
    public class FieldValidationPlugin : IPlugin
    {
        // --- Adapt these to your environment ---
        private const string TargetEntityLogicalName = "new_entry";
        private const string RequiredParentLookupField = "new_parenttaskid";
        private const string CategoryLookupField = "new_categoryid";
        private const string ResourceLookupField = "new_resourceid";
        private const string PreImageAlias = "PreImage";

        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = serviceFactory.CreateOrganizationService(context.UserId);
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            if (context.InputParameters["Target"] is not Entity target)
            {
                return;
            }

            if (!string.Equals(target.LogicalName, TargetEntityLogicalName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (context.MessageName != "Create" && context.MessageName != "Update")
            {
                return;
            }

            tracing.Trace($"[FieldValidationPlugin] Message={context.MessageName}, Entity={target.LogicalName}, Id={target.Id}");

            // --- Validation 1: required parent/related record ---
            EntityReference parentRef = ResolveAttribute<EntityReference>(
                target, RequiredParentLookupField, context, PreImageAlias);

            if (parentRef == null)
            {
                tracing.Trace("[Validation 1] FAILED — required parent/related record is missing.");
                throw new InvalidPluginExecutionException(
                    "This record cannot be saved without a related Task/Category assigned. " +
                    "Please select one before saving.");
            }

            tracing.Trace("[Validation 1] PASSED.");

            // --- Validation 2: category must resolve to a valid rate ---
            EntityReference categoryRef = ResolveAttribute<EntityReference>(
                target, CategoryLookupField, context, PreImageAlias);
            EntityReference resourceRef = ResolveAttribute<EntityReference>(
                target, ResourceLookupField, context, PreImageAlias);

            decimal? rate = RatePriceListResolver.GetRateForCategory(service, tracing, categoryRef);

            if (rate.HasValue && rate.Value > 0)
            {
                tracing.Trace($"[Validation 2] PASSED — direct rate found: {rate.Value}");
                return;
            }

            tracing.Trace("[Validation 2] Direct rate not found — attempting fallback resolution.");

            EntityReference fallbackCategory = CategoryFallbackResolver.ResolveDefaultCategoryForResource(
                service, tracing, resourceRef);

            if (fallbackCategory == null)
            {
                tracing.Trace("[Validation 2] FAILED — no fallback category could be resolved.");
                throw new InvalidPluginExecutionException(
                    "The selected category has no configured rate, and no valid fallback role " +
                    "could be found for the associated resource. Please correct the category/role " +
                    "before saving.");
            }

            decimal? fallbackRate = RatePriceListResolver.GetRateForCategory(service, tracing, fallbackCategory);

            if (!fallbackRate.HasValue || fallbackRate.Value <= 0)
            {
                tracing.Trace("[Validation 2] FAILED — fallback category also has no valid rate.");
                throw new InvalidPluginExecutionException(
                    "The selected category has no configured rate, and the resolved fallback role " +
                    "also has no valid rate. Please contact your administrator.");
            }

            // Fallback succeeded — auto-correct the stored category on the target record.
            tracing.Trace($"[Validation 2] Fallback succeeded — correcting category to {fallbackCategory.Id}, rate={fallbackRate.Value}");
            target[CategoryLookupField] = fallbackCategory;
        }

        /// <summary>
        /// Reads an attribute from the Target; if not present (common on
        /// Update requests where only changed fields are included), falls
        /// back to reading it from the registered PreImage.
        /// </summary>
        private static T ResolveAttribute<T>(Entity target, string attributeName, IPluginExecutionContext context, string preImageAlias)
        {
            if (target.Contains(attributeName))
            {
                return target.GetAttributeValue<T>(attributeName);
            }

            if (context.PreEntityImages.Contains(preImageAlias))
            {
                var preImage = context.PreEntityImages[preImageAlias];
                if (preImage.Contains(attributeName))
                {
                    return preImage.GetAttributeValue<T>(attributeName);
                }
            }

            return default;
        }
    }
}
