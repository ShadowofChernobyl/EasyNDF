using EasyNdf.App.Controls;
using EasyNdf.Data.Units;

namespace EasyNdf.App.Units;

/// <summary>
/// Which units are selected, shared by the tiles and rows that show units, so each can show whether it is one of them.
/// Each unit is the one read, not another alike.
/// </summary>
public sealed class UnitSelection() : Selection<Unit>(ReferenceEqualityComparer.Instance);
