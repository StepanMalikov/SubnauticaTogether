package com.newyear.entity;

import com.newyear.block.StockingBlock;
import com.newyear.block.entity.StockingBlockEntity;
import com.newyear.config.NewYearConfig;
import com.newyear.registry.ModContent;
import net.minecraft.core.BlockPos;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.vehicle.boat.Boat;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.levelgen.Heightmap;
import net.minecraft.world.phys.Vec3;

/**
 * Server-controlled seasonal flyby. The sleigh follows a cubic Bezier path,
 * drops slow-falling gifts and may fill nearby stockings once per flyby.
 */
public final class SantaSleighEntity extends Boat {
    private Vec3 routeStart = Vec3.ZERO;
    private Vec3 controlOne = Vec3.ZERO;
    private Vec3 controlTwo = Vec3.ZERO;
    private Vec3 routeEnd = Vec3.ZERO;
    private Vec3 flightVelocity = Vec3.ZERO;
    private int flightAge;
    private int flightDuration;
    private int giftsRemaining;
    private int stockingsFilled;
    private boolean flybyConfigured;
    private boolean bezierRoute;

    public SantaSleighEntity(EntityType<? extends Boat> type, Level level) {
        super(type, level, () -> ModContent.item("sled"));
        setNoGravity(true);
    }

    public void beginFlyby(Vec3 velocity, int durationTicks, int giftDrops) {
        flightVelocity = velocity;
        flightDuration = Math.max(100, durationTicks);
        giftsRemaining = Math.max(0, giftDrops);
        flightAge = 0;
        stockingsFilled = 0;
        flybyConfigured = true;
        bezierRoute = false;
        setNoGravity(true);
        setDeltaMovement(velocity);
    }

    public void beginBezierFlyby(Vec3 start, Vec3 firstControl, Vec3 secondControl,
                                  Vec3 end, int durationTicks, int giftDrops) {
        routeStart = start;
        controlOne = firstControl;
        controlTwo = secondControl;
        routeEnd = end;
        flightDuration = Math.max(100, durationTicks);
        giftsRemaining = Math.max(0, giftDrops);
        flightAge = 0;
        stockingsFilled = 0;
        flybyConfigured = true;
        bezierRoute = true;
        setNoGravity(true);
        setPos(start.x, start.y, start.z);
    }

    @Override
    public void tick() {
        super.tick();
        if (level().isClientSide() || !flybyConfigured) return;

        flightAge++;
        setNoGravity(true);

        if (bezierRoute) {
            double t = Math.min(1.0, flightAge / (double) flightDuration);
            Vec3 next = cubicBezier(routeStart, controlOne, controlTwo, routeEnd, t);
            Vec3 delta = next.subtract(position());
            setDeltaMovement(delta);
            setPos(next.x, next.y, next.z);
            if (delta.horizontalDistanceSqr() > 1.0E-5) {
                setYRot((float) (Math.toDegrees(Math.atan2(-delta.x, delta.z))));
            }
        } else {
            setDeltaMovement(flightVelocity);
            setPos(getX() + flightVelocity.x, getY() + flightVelocity.y, getZ() + flightVelocity.z);
        }

        if (giftsRemaining > 0 && flightAge % 80 == 0) {
            dropGift();
            giftsRemaining--;
        }

        if (flightAge >= flightDuration) {
            discard();
        }
    }

    private static Vec3 cubicBezier(Vec3 p0, Vec3 p1, Vec3 p2, Vec3 p3, double t) {
        double u = 1.0 - t;
        double uu = u * u;
        double tt = t * t;
        double a = uu * u;
        double b = 3.0 * uu * t;
        double c = 3.0 * u * tt;
        double d = tt * t;
        return p0.scale(a).add(p1.scale(b)).add(p2.scale(c)).add(p3.scale(d));
    }

    private void dropGift() {
        var giftItem = ModContent.item("gift_box");
        if (giftItem == null) return;

        ParachuteGiftEntity gift = new ParachuteGiftEntity(
                level(), getX(), getY() - 0.8, getZ(),
                new net.minecraft.world.item.ItemStack(giftItem)
        );
        gift.setDeltaMovement(0.0, -0.025, 0.0);
        level().addFreshEntity(gift);
        fillStockingsUnderFlight();
    }

    private void fillStockingsUnderFlight() {
        NewYearConfig.CommonData config = NewYearConfig.COMMON;
        if (!config.santaFillStockings || stockingsFilled >= config.santaMaxStockingsPerFlyby
                || !(level() instanceof ServerLevel serverLevel)) {
            return;
        }

        BlockPos heightProbe = BlockPos.containing(getX(), serverLevel.getMaxY() - 1, getZ());
        BlockPos ground = serverLevel.getHeightmapPos(Heightmap.Types.MOTION_BLOCKING_NO_LEAVES, heightProbe);
        var stockingBlock = ModContent.block("gift_stocking");
        if (stockingBlock == null) return;

        outer:
        for (BlockPos pos : BlockPos.betweenClosed(
                ground.offset(-6, -2, -6), ground.offset(6, 4, 6))) {
            var state = serverLevel.getBlockState(pos);
            if (!state.is(stockingBlock) || state.getValue(StockingBlock.FILLED)) continue;
            if (!(serverLevel.getBlockEntity(pos) instanceof StockingBlockEntity stocking)) continue;
            if (stocking.fillBonus(StockingBlock.chooseReward(serverLevel))) {
                serverLevel.setBlock(pos, state.setValue(StockingBlock.FILLED, true), 3);
                stockingsFilled++;
                if (stockingsFilled >= config.santaMaxStockingsPerFlyby) break outer;
            }
        }
    }
}
