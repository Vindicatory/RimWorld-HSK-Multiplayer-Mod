using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client.Patches;

internal static class HskEmbryoOrderCleanup
{
    internal static void Cancel<TBill, TIngredient>(TIngredient embryo, IEnumerable<TBill> bills,
        Func<TBill, IEnumerable<TIngredient>> implantIngredients, Action<TBill> delete)
    {
        foreach (var bill in bills.Where(bill => implantIngredients(bill)?.Contains(embryo) == true).ToArray())
            delete(bill);
    }
}
