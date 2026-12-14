using System.ComponentModel.DataAnnotations;
using PostTxHub.Api.Requests;
using PostTxHub.Contracts;

namespace PostTxHub.UnitTests;

public class CreateTransactionRequestTests
{

    public static CreateTransactionRequest ValidRequest() => new()
    {
        ExternalId = "new-test2",
        Type = TransactionType.Card,
        Amount = 259,
        Currency = "EUR",
        AccountId = "BG80BNBG96611020345678"
    };

    public static bool IsValid(CreateTransactionRequest request)
    {
        var results = new List<ValidationResult>();
        return Validator.TryValidateObject(
            request, new ValidationContext(request), results, validateAllProperties: true);
    }

    [Fact]
    public void Valid_request_passes()
    {
        Assert.True(IsValid(ValidRequest()));
    }

    [Fact]
    public void Smallest_allowed_amount_passes()
    {
        var request = ValidRequest() with { Amount = 0.01m };
        Assert.True(IsValid(request));
    }

    [Fact]
    public void Zero_amount_is_rejected()
    {
        var request = ValidRequest() with { Amount = 0 };
        Assert.False(IsValid(request));
    }


    [Fact]
    public void Amount_above_the_limit_is_rejected()
    {
        var request = ValidRequest() with { Amount = 1_000_000_000.01m };
        Assert.False(IsValid(request));
    }
    
    [Theory]
    [InlineData("usd")]
    [InlineData("EURO")]
    [InlineData("US")]
    [InlineData("12A")]
    public void Invalid_currency_is_rejected(string currency) 
    {
        var request = ValidRequest() with { Currency = currency };
        Assert.False(IsValid(request));
    }

    [Fact]
    public void Empty_external_id_is_rejected()
    {
        var request = ValidRequest() with {ExternalId = string.Empty}; 
        Assert.False(IsValid(request));
    }
    [Fact]
    public void External_id_longer_than_64_is_rejected()
    {
        var request = ValidRequest() with { ExternalId = new string('x', 65) };
        Assert.False(IsValid(request));
    }
}
