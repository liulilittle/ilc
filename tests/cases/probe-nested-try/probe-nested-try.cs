using System;

public class Program
{
    public static void Main()
    {
        // M1: nested try regions -- outer try/catch wraps inner try/finally.
        int r = 0;
        try
        {
            try
            {
                r = 1;
            }
            finally
            {
                r = 2;
            }
            r = 3;
        }
        catch (Exception ex)
        {
            r = -1;
        }
        Console.WriteLine("n1=" + r);

        // inner throws, outer catches
        r = 0;
        try
        {
            try
            {
                throw new InvalidOperationException("inner");
            }
            finally
            {
                r = 10;
            }
        }
        catch (InvalidOperationException ex)
        {
            r = 20;
        }
        Console.WriteLine("n2=" + r);

        // inner finally + return in outer try, no exception
        r = 0;
        try
        {
            try
            {
                r = 7;
            }
            finally
            {
                r += 1;
            }
        }
        finally
        {
            r += 100;
        }
        Console.WriteLine("n3=" + r);

        // three-level nesting with inner finally modifying
        r = 0;
        try
        {
            try
            {
                try
                {
                    r = 1;
                }
                finally
                {
                    r = 2;
                }
            }
            finally
            {
                r = 3;
            }
        }
        finally
        {
            r = 4;
        }
        Console.WriteLine("n4=" + r);

        // nested catch inside try
        r = 0;
        try
        {
            try
            {
                throw new DivideByZeroException();
            }
            catch (DivideByZeroException)
            {
                r = 30;
            }
            r = 31;
        }
        catch (Exception)
        {
            r = -2;
        }
        Console.WriteLine("n5=" + r);
    }
}