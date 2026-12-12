-- Author: CoreXI7 - 2026/12/12
-- Fix for npc_ai_params rows with Lua syntax errors
-- Without this, the server logs "Impossible to parse npc_ai_params" for these rows and the NPCs run without their AI params
-- Each UPDATE only changes the exact typo and does nothing if it was already applied

-- 443 (npc 798, Archer): missing ',' after "rangedDef = {15926}",
-- and "makeAGap = 12449" is a bare number where ArcherCombatSkill expects a table (other archer rows use "makeAGap = { id }")
UPDATE "npc_ai_params" SET "ai_param" = replace(replace("ai_param", 'rangedDef = {15926} --', 'rangedDef = {15926}, --'), 'makeAGap = 12449,', 'makeAGap = { 12449 },')
WHERE "id" = 443 AND ("ai_param" LIKE '%rangedDef = {15926} --%' OR "ai_param" LIKE '%makeAGap = 12449,%');

-- 835 (npc 5877, Flytrap): "melee = { [2,12279] }" is not a valid Lua list, other flytrap rows use "melee = { 2, 12279 }"
UPDATE "npc_ai_params" SET "ai_param" = replace("ai_param", '{ [2,12279] }', '{ 2, 12279 }')
WHERE "id" = 835 AND "ai_param" LIKE '%{ [2,12279] }%';

-- 1975 (npc 12169, BigMonster): the combatSkills table is never closed, add the missing '}'
UPDATE "npc_ai_params" SET "ai_param" = "ai_param" || char(13, 10) || '}'
WHERE "id" = 1975
  AND length("ai_param") - length(replace("ai_param", '{', '')) = length("ai_param") - length(replace("ai_param", '}', '')) + 1;
