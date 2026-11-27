using MafService.Application.Boundaries.Registers;
using MafService.Domain.ValueObjects;
using MafService.WebApi.UseCases.V1.Register;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using Xunit;
using DomainEntity =  MafService.Infrastructure.PersistenceLayer.SQLServer;

namespace MafService.UnitTests.PresenterTests;

public sealed class RegisterPresenterTests
{
    [Fact]
    public void GivenValidData_Handle_WritesOkObjectResult()
    {
        var customer = new DomainEntity.Customer(
            new SSN("198608178888"),
            new Name("Nocco Giovanni Emanuele"));

        var account = new DomainEntity.Account(
            customer);

        var registerOutput = new RegisterOutput(
            customer,
            account);

        var sut = new RegisterPresenter();
        sut.Standard(registerOutput);

        var actual = Assert.IsType<CreatedAtRouteResult>(sut.ViewModel);
        Assert.Equal((int)HttpStatusCode.Created, actual.StatusCode);

        var actualValue = (RegisterResponse?)actual?.Value;
        Assert.Equal(customer.Id, actualValue?.CustomerId);
    }
}