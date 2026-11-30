# Steambirds Alliance Revive 0.10.0 (in progress)

**Status: not released.** This file is fed with every change until 0.10.0 is out; add a line here (English and Portuguese) in the same change
that touches the game, the server, the launcher or the editors. / **Em andamento:** este arquivo recebe cada alteração até o lançamento da 0.10.0.

Base: 0.9.0 (29/11/2026). / Base: 0.9.0 (29/11/2026).

## English

### Launcher and editor

### Maps

### Server

### Fixes

- Damage boost of the clouds, blasts and auras (Quad, Duster, Assault, walker...): the boost reaches the plane itself, not only the hits counted by the server. The shots are stronger on the screen too, their numbers are yellow, and the plane (yours or an ally in the cloud) shows the sparkle of the boost. Uses the boost of the game: a boosted main gun fires double shots at a lower rate (x1.3 in total at level 0). Needs plugin **1.23.0**; a client without it keeps the old way (the server multiplies the hits).
- The boost of a cloud no longer reaches a plane at the same coordinates in another dungeon instance.
- Poison clouds and blasts (Hog, Old Faithful): the damage shows as numbers on the enemy, twice per second, and the poison hit effect plays. Plugin 1.23.0 shows all of them; without it, one every 3 seconds per enemy.
- Assault: the bash takes health from the enemies it hits. The client reports it with 0 damage; the plugin 1.23.0 puts the number on the screen in the report, and without it the server uses the damage of the game data (24). Reconstruction: the pilot skills that change the bash do not count in that second case.
- Dagger knight: the shield blast turns on the real shield of the game on the plane and on every ally inside the blast: it shows on the screen (for the other players too) and divides the damage taken (x2.5 at level 0, for 3 seconds). The damage resistance aura (Shieldmaiden) works the same way. Needs plugin 1.23.0; for a client without it the server still gives back part of the lost health, as before.
- Heal and shield clouds: the effect clock is separate for each server (Nexus, world, dungeon), so a half-second blast is never skipped, and a cloud no longer reaches a plane in another dungeon instance.
- Plugin Steambirds Quieter **1.23.0**: class ability fixes (`CloudEffectFixes.cs`; `[Fixes] FixClassAbilities` in its config turns them off).

## Português

### Launcher e editor

### Mapas

### Servidor

### Correções

- Bônus de dano das nuvens, explosões e auras (Quad, Duster, Assault, walker...): o bônus chega ao próprio avião, não só aos acertos contados pelo servidor. Os tiros ficam mais fortes na tela também, os números ficam amarelos e o avião (o seu ou o de um aliado na nuvem) mostra o brilho do bônus. Usa o bônus do jogo: a arma principal com bônus dispara tiros duplos numa cadência menor (x1,3 no total no nível 0). Precisa do plugin **1.23.0**; um cliente sem ele continua do jeito antigo (o servidor multiplica os acertos).
- O bônus de uma nuvem não chega mais a um avião nas mesmas coordenadas em outra instância de dungeon.
- Nuvens e explosões de veneno (Hog, Old Faithful): o dano aparece em números sobre o inimigo, duas vezes por segundo, com o efeito de veneno. O plugin 1.23.0 mostra todos; sem ele, um a cada 3 segundos por inimigo.
- Assault: a investida (bash) tira vida dos inimigos que acerta. O cliente a informa com dano 0; o plugin 1.23.0 põe no aviso o número mostrado na tela, e sem ele o servidor usa o dano dos dados do jogo (24). Reconstrução: nesse segundo caso as habilidades de piloto que mudam a investida não contam.
- Dagger knight: a explosão de escudo liga o escudo de verdade do jogo no avião e em cada aliado dentro dela: ele aparece na tela (para os outros jogadores também) e divide o dano recebido (x2,5 no nível 0, por 3 segundos). A aura de resistência a dano (Shieldmaiden) funciona do mesmo jeito. Precisa do plugin 1.23.0; para um cliente sem ele o servidor continua devolvendo parte da vida perdida, como antes.
- Nuvens de cura e de escudo: o relógio dos efeitos é separado para cada servidor (Nexus, mundo, dungeon), então uma explosão de meio segundo nunca é pulada, e uma nuvem não alcança mais um avião em outra instância de dungeon.
- Plugin Steambirds Quieter **1.23.0**: correções das habilidades das classes (`CloudEffectFixes.cs`; `[Fixes] FixClassAbilities` no config dele desliga).
