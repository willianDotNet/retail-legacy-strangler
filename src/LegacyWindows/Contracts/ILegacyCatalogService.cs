using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.ServiceModel;

namespace Aurora.LegacyRetail.Contracts
{
    [ServiceContract(Namespace = "http://aurora.varejo.local/legacy/catalog/2018")]
    public interface ILegacyCatalogService
    {
        [OperationContract]
        List<LegacyProductDto> GetProducts();

        [OperationContract]
        LegacyProductDto GetProductBySku(string sku);

        [OperationContract]
        LegacyProductDto UpdateProductPrice(string sku, decimal newPrice);

        [OperationContract]
        LegacyOrderResultDto CreateOrder(string sku, int quantity, string customerName);
    }

    [DataContract]
    public class LegacyProductDto
    {
        [DataMember] public string Sku { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public string Category { get; set; }
        [DataMember] public decimal Price { get; set; }
        [DataMember] public int Stock { get; set; }
        [DataMember] public bool Active { get; set; }
    }

    [DataContract]
    public class LegacyOrderResultDto
    {
        [DataMember] public string OrderId { get; set; }
        [DataMember] public string Sku { get; set; }
        [DataMember] public int Quantity { get; set; }
        [DataMember] public decimal TotalAmount { get; set; }
        [DataMember] public DateTime CreatedAtUtc { get; set; }
    }
}
