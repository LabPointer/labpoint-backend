using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Backend.Convention;

public sealed class ApiRoutePrefixConvention : IApplicationModelConvention
{
    private static readonly AttributeRouteModel Prefix =
        new(new RouteAttribute("api"));

    public void Apply(ApplicationModel application)
    {
        foreach (var controller in application.Controllers)
        {
            foreach (var selector in controller.Selectors)
            {
                selector.AttributeRouteModel =
                    AttributeRouteModel.CombineAttributeRouteModel(
                        Prefix,
                        selector.AttributeRouteModel);
            }
        }
    }
}
