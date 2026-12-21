using Unity.Collections;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    // Each cell is the centreline or one mirrored pair, ordered from the inside out.
    // An ordinary branch fits every socket, even if all optional traits are disabled.
    internal struct BossPlan
    {
        private const BossTrait Braced = BossTrait.Halo | BossTrait.Spine | BossTrait.Carrier;
        private const BossTrait Limbs = BossTrait.Pincer | BossTrait.Wing | BossTrait.Octopus |
            BossTrait.Spider | BossTrait.Spine | BossTrait.Carrier;
        private FixedList64Bytes<BossTrait> cells;

        internal readonly int Pairs => cells.Length - 1;
        internal readonly BossTrait Axis => cells[0];
        internal readonly BossTrait Pair(int index)
        {
            return cells[index + 1];
        }

        internal static BossTrait Accent(in BossBias bias, ref Random random)
        {
            return Pick(Braced | Limbs | BossTrait.Comet, 0, bias, ref random);
        }

        internal static BossPlan Resolve(in BossBias bias, BossTrait accent, ref Random random, bool major = false)
        {
            var pairs = major ? 4 : random.NextInt(3, 5);
            var plan = new BossPlan();
            var enabled = BossTrait.Branch;
            for (var bit = 2; bit <= (int)BossTrait.Spider; bit <<= 1)
            {
                if (bias.Weight((BossTrait)bit) > 0f)
                {
                    enabled |= (BossTrait)bit;
                }
            }

            var axis = Braced | BossTrait.Branch;
            if (pairs == 3)
            {
                axis |= BossTrait.Comet;
            }

            plan.cells.Add(enabled & axis);
            for (var i = 0; i < pairs; i++)
            {
                var options = Limbs | BossTrait.Branch;
                // Claws curl below the core. Feathers need space outside the shoulders.
                options &= i < 2 ? ~BossTrait.Wing : ~BossTrait.Pincer;
                plan.cells.Add(enabled & options);
            }

            var slot = plan.MostConstrained();
            while (slot >= 0)
            {
                var choice = Pick(plan.cells[slot], accent, bias, ref random);
                plan.Collapse(slot, choice);
                slot = plan.MostConstrained();
            }

            return plan;
        }

        private readonly int MostConstrained()
        {
            var smallest = int.MaxValue;
            var slot = -1;
            for (var i = 0; i < cells.Length; i++)
            {
                var count = math.countbits((uint)cells[i]);
                if (count > 1 && count < smallest)
                {
                    smallest = count;
                    slot = i;
                }
            }

            return slot;
        }

        private void Collapse(int slot, BossTrait choice)
        {
            cells[slot] = choice;
            // Bays need a second rigid anchor. Propagate that dependency in both directions.
            if (slot != 0 && choice == BossTrait.Carrier)
            {
                cells[0] &= Braced;
            }

            for (var i = 1; i < cells.Length; i++)
            {
                if ((Axis & Braced) == 0)
                {
                    cells[i] &= ~BossTrait.Carrier;
                }

                if (i != slot && choice is BossTrait.Wing or BossTrait.Pincer)
                {
                    cells[i] &= ~choice;
                }
            }
        }

        private static BossTrait Pick(BossTrait options, BossTrait accent, in BossBias bias, ref Random random)
        {
            var total = 0f;
            var selected = BossTrait.Branch;
            for (var bit = 1; bit <= (int)BossTrait.Spider; bit <<= 1)
            {
                var trait = (BossTrait)bit;
                if ((options & trait) == 0)
                {
                    continue;
                }

                var weight = math.max(0f, bias.Weight(trait));
                if (trait == accent)
                {
                    weight *= 1f + math.max(0f, bias.Focus);
                }

                total += weight;
                if (random.NextFloat() * total < weight)
                {
                    selected = trait;
                }
            }

            return selected;
        }
    }
}
