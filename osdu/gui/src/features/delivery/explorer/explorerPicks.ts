// How the values listed under a condition's property are checked: one checked is the value the condition compares, a
// second turns it into a condition on several, and a condition on several left with one is asked as one
// (osdu/docs/reference/concepts/explorer.md, Conditions and properties). Kept apart from the editor so the unit tier
// reads it, which cannot import the explorer's API module.

/** A condition of the explorer: `ExplorerCondition` (src/api/explorer.ts), restated since this module cannot import it. */
export type PickCondition = "is" | "isNot" | "anyOf" | "noneOf" | "contains" | "startsWith" | "range" | "exists" | "missing";

/** What the condition editor holds of what is compared: the condition, its one value, and its several values. */
export interface PickState {
  condition: PickCondition;
  value: string;
  values: string[];
}

/** Whether `condition` compares several whole values. */
export function comparesSeveral(condition: PickCondition): boolean {
  return condition === "anyOf" || condition === "noneOf";
}

/** The condition on several whole values that `condition` becomes once a second value is checked; null for one that compares none. */
function severalOf(condition: PickCondition): PickCondition | null {
  switch (condition) {
    case "is":
    case "contains":
    case "startsWith":
    case "anyOf":
      return "anyOf";
    case "isNot":
    case "noneOf":
      return "noneOf";
    default:
      return null;
  }
}

/** The condition on one value that `condition` on several is asked as when it holds one; null for one that compares one already. */
function oneOf(condition: PickCondition): PickCondition | null {
  return condition === "anyOf" ? "is" : condition === "noneOf" ? "isNot" : null;
}

/** Whether a value listed is checked beside others under `condition`: one on several values, or one a second value turns into such, among the conditions `allowed`. */
export function checksSeveral(condition: PickCondition, allowed: readonly PickCondition[]): boolean {
  const several = severalOf(condition);
  return several !== null && allowed.includes(several);
}

/**
 * What the editor holds once `picked` is clicked among the values `listed`. Under a condition on several values the click
 * checks or unchecks it. Under one on a single value it unchecks the value it is; beside a value listed and checked it
 * turns the condition into one on both (`is one of`, or `is none of` from `is not`) where the property allows it; else it
 * replaces the value, which may be text being typed rather than a value held. A value picked under a search by words or by
 * start is a whole value, asked as `is`.
 */
export function pickValue(state: PickState, picked: string, listed: readonly string[], allowed: readonly PickCondition[]): PickState {
  if (comparesSeveral(state.condition)) {
    const values = state.values.includes(picked) ? state.values.filter((other) => other !== picked) : [...state.values, picked];
    return { ...state, values };
  }

  if (picked === state.value) {
    return { ...state, value: "" };
  }

  const several = severalOf(state.condition);
  if (state.value !== "" && listed.includes(state.value) && several !== null && allowed.includes(several)) {
    return { condition: several, value: "", values: [state.value, picked] };
  }

  const whole = state.condition === "contains" || state.condition === "startsWith" ? "is" : state.condition;
  return { ...state, condition: whole, value: picked };
}

/**
 * The condition as it is applied: one on several values holding just one is asked as `is` (`is not` for `is none of`)
 * where the property allows it, which the search service asks the same way and its chip says plainly.
 */
export function askedAs(state: PickState, allowed: readonly PickCondition[]): PickState {
  const one = oneOf(state.condition);
  return one !== null && state.values.length === 1 && allowed.includes(one) ? { condition: one, value: state.values[0], values: [] } : state;
}
