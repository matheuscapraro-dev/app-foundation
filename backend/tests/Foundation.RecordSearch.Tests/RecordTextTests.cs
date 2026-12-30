namespace Foundation.RecordSearch.Tests;

public class RecordTextTests
{
    [Fact]
    public void Money_and_days_read_the_brazilian_way_and_a_line_skips_what_is_missing()
    {
        Assert.Equal("R$ 1.234,50", RecordText.Money(1234.5m));
        Assert.Equal("05/12/2026", RecordText.Day(new DateOnly(2026, 12, 5)));
        Assert.Equal("Acme · Em produção", RecordMatch.Line("Acme", null, " ", "Em produção"));
    }
}
