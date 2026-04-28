using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;


namespace CTKPreventOfficerCreateExternalInv
{
    public class Validation : IPlugin
    {
        private const string ExternalInvoiceEntityName = "ctk_externalinvoices";
        private const string WorkOrderEntityName = "msdyn_workorder";
        private const string WorkOrderLookupOnExternalInvoice = "ctk_workorder";

        private const string WorkOrderCreatorRoleName = "CTK-Mobile-Technician";
        private const string CurrentUserRoleName = "CTK-Mobile-Officer";

        public void Execute(IServiceProvider serviceProvider)
        {
            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            ITracingService tracing =
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IOrganizationServiceFactory serviceFactory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            IOrganizationService service =
                serviceFactory.CreateOrganizationService(context.UserId);

            try
            {
                if (!string.Equals(context.MessageName, "Create", StringComparison.OrdinalIgnoreCase))
                    return;

                if (!string.Equals(context.PrimaryEntityName, ExternalInvoiceEntityName, StringComparison.OrdinalIgnoreCase))
                    return;

                if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is Entity))
                    return;

                if (context.Depth > 1)
                    return;

                Entity target = (Entity)context.InputParameters["Target"];

                EntityReference workOrderRef = target.GetAttributeValue<EntityReference>(WorkOrderLookupOnExternalInvoice);
                if (workOrderRef == null)
                {
                    tracing.Trace("Work Order lookup is empty. Validation skipped.");
                    return;
                }

                tracing.Trace("External Invoice validation started.");
                tracing.Trace("Work Order Id: {0}", workOrderRef.Id);
                tracing.Trace("Current User Id: {0}", context.InitiatingUserId);

                Entity workOrder = service.Retrieve(
                    WorkOrderEntityName,
                    workOrderRef.Id,
                    new ColumnSet("createdby", "msdyn_name")
                );

                EntityReference createdByRef = workOrder.GetAttributeValue<EntityReference>("createdby");
                string workOrderName = workOrder.GetAttributeValue<string>("msdyn_name");

                if (createdByRef == null)
                {
                    tracing.Trace("Work Order createdby is null. Validation skipped.");
                    return;
                }

                bool isWorkOrderCreatedByMobileTech =
                    UserHasRole(service, createdByRef.Id, WorkOrderCreatorRoleName, tracing);

                bool isCurrentUserMobileOfficer =
                    UserHasRole(service, context.InitiatingUserId, CurrentUserRoleName, tracing);

                tracing.Trace("Work Order creator has role CTK-Mobile-Tech: {0}", isWorkOrderCreatedByMobileTech);
                tracing.Trace("Current user has role CTK-Mobile-Officer: {0}", isCurrentUserMobileOfficer);

                if (isWorkOrderCreatedByMobileTech && isCurrentUserMobileOfficer)
                {
                    string creatorName = !string.IsNullOrWhiteSpace(createdByRef.Name)
                        ? createdByRef.Name
                        : "the Work Order creator";

                    string woName = !string.IsNullOrWhiteSpace(workOrderName)
                        ? workOrderName
                        : workOrderRef.Name ?? "the selected Work Order";

                    throw new InvalidPluginExecutionException(
                        $"You are not allowed to create an External Invoice for this Work Order."
                    );
                }

                tracing.Trace("External Invoice validation passed.");
            }
            catch (InvalidPluginExecutionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                tracing.Trace("PreventExternalInvoiceCreateByOfficerIfWorkOrderCreatedByTech Error: {0}", ex.ToString());
                throw new InvalidPluginExecutionException(
                    "An error occurred while validating External Invoice creation."
                );
            }
        }

        private bool UserHasRole(IOrganizationService service, Guid userId, string roleName, ITracingService tracing)
        {
            QueryExpression query = new QueryExpression("role")
            {
                ColumnSet = new ColumnSet("name"),
                TopCount = 1
            };

            query.Criteria.AddCondition("name", ConditionOperator.Equal, roleName);

            LinkEntity userRoleLink = new LinkEntity(
                "role",
                "systemuserroles",
                "roleid",
                "roleid",
                JoinOperator.Inner
            );

            userRoleLink.LinkCriteria.AddCondition("systemuserid", ConditionOperator.Equal, userId);

            query.LinkEntities.Add(userRoleLink);

            EntityCollection result = service.RetrieveMultiple(query);

            bool hasRole = result.Entities.Count > 0;
            tracing.Trace("User {0} has role '{1}' = {2}", userId, roleName, hasRole);

            return hasRole;
        }
    }
}
