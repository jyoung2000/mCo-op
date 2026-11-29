package org.slf4j.impl;

import dropin.forge.Log4jLoggerFactory;
import org.slf4j.ILoggerFactory;
import org.slf4j.spi.LoggerFactoryBinder;

/**
 * SLF4J 1.7's binding for the Forge 1.12.2 jar: tunnel/ (upstream) and mc/ log through SLF4J, which Forge 1.12.2 does
 * not ship; this sends it to the game's log4j through log4j-api's stable {@code LogManager}/{@code Logger} calls, so it
 * works with whichever log4j 2.x the launcher puts on the class path. SLF4J finds this class by its name; in the mod jar
 * both are relocated together (dropin.shadow.slf4j).
 */
public final class StaticLoggerBinder implements LoggerFactoryBinder {
    private static final StaticLoggerBinder SINGLETON = new StaticLoggerBinder();

    /** Read by SLF4J's version check. Not final, as SLF4J's own bindings declare it (the compiler would inline it). */
    public static String REQUESTED_API_VERSION = "1.6.99";

    private final ILoggerFactory factory = new Log4jLoggerFactory();

    private StaticLoggerBinder() {
    }

    public static StaticLoggerBinder getSingleton() {
        return SINGLETON;
    }

    @Override
    public ILoggerFactory getLoggerFactory() {
        return factory;
    }

    @Override
    public String getLoggerFactoryClassStr() {
        return Log4jLoggerFactory.class.getName();
    }
}
